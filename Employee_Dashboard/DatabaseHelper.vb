Imports System.Data
Imports MySqlConnector
Imports BCrypt.Net

Public Class DatabaseHelper
    Private Shared ReadOnly ConnectionString As String = BuildConnectionString()

    Private Shared Function BuildConnectionString() As String
        Dim host As String = GetEnvOrDefault("DB_HOST", "127.0.0.1")
        Dim port As String = GetEnvOrDefault("DB_PORT", "3306")
        Dim dbName As String = GetEnvOrDefault("DB_NAME", "employee")
        Dim user As String = GetEnvOrDefault("DB_USER", "root")
        Dim password As String = GetEnvOrDefault("DB_PASSWORD", "")

        Return $"Server={host};Port={port};Database={dbName};Uid={user};Pwd={password};AllowZeroDateTime=True;ConvertZeroDateTime=True;"
    End Function

    Private Shared Function GetEnvOrDefault(key As String, fallback As String) As String
        Dim value As String = Environment.GetEnvironmentVariable(key)
        If value Is Nothing Then Return fallback
        If key <> "DB_PASSWORD" AndAlso String.IsNullOrWhiteSpace(value) Then Return fallback
        Return value
    End Function

    Private Shared Function SanitizeAuditDetails(details As String) As String
        If String.IsNullOrWhiteSpace(details) Then Return ""
        Dim cleaned As String = details.Replace(vbCr, " ").Replace(vbLf, " ").Trim()
        If cleaned.Length > 500 Then cleaned = cleaned.Substring(0, 500)
        Return cleaned
    End Function

    Private Shared Function CanReadSalaryFor(targetEmployeeId As Integer) As Boolean
        If Not UserSession.IsLoggedIn Then Return False
        Dim canReadOwn As Boolean = (targetEmployeeId = UserSession.CurrentUserId AndAlso UserSession.HasPermission(Permission.ReadOwnPayroll))
        Dim canReadAll As Boolean = UserSession.HasPermission(Permission.ReadAllPayroll)
        Return canReadOwn OrElse canReadAll
    End Function

    Private Shared Function ComputeWithholdingTax(gross As Double, sss As Double, philHealth As Double, pagIbig As Double) As Double
        Dim taxable As Double = Math.Max(0.0, gross - (sss + philHealth + pagIbig))
        If taxable <= 20833.0 Then
            Return 0.0
        ElseIf taxable <= 33333.0 Then
            Return Math.Round((taxable - 20833.0) * 0.15, 2)
        ElseIf taxable <= 66667.0 Then
            Return Math.Round(1875.0 + (taxable - 33333.0) * 0.2, 2)
        Else
            Return Math.Round(8541.67 + (taxable - 66667.0) * 0.25, 2)
        End If
    End Function

    Public Shared Function GetConnection() As MySqlConnection
        Return New MySqlConnection(ConnectionString)
    End Function

    Public Shared Sub EnsureAuditLogsTable()
        Try
            Using conn = GetConnection()
                conn.Open()
                Dim sql As String =
                    "CREATE TABLE IF NOT EXISTS audit_logs (" &
                    "log_id INT(11) NOT NULL AUTO_INCREMENT, " &
                    "timestamp_utc VARCHAR(40) NOT NULL, " &
                    "actor_user_id INT(11) NOT NULL, " &
                    "actor_role VARCHAR(32) NOT NULL, " &
                    "action_type VARCHAR(40) NOT NULL, " &
                    "target_user_id INT(11) NULL, " &
                    "outcome VARCHAR(16) NOT NULL, " &
                    "details VARCHAR(500) NULL, " &
                    "PRIMARY KEY (log_id), " &
                    "KEY idx_audit_actor (actor_user_id), " &
                    "KEY idx_audit_action (action_type), " &
                    "KEY idx_audit_timestamp (timestamp_utc)" &
                    ") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;"
                Using cmd As New MySqlCommand(sql, conn)
                    cmd.ExecuteNonQuery()
                End Using
            End Using
        Catch ex As Exception
        End Try
    End Sub

    Public Shared Sub LogAuditEvent(actionType As String,
                                    targetUserId As Integer?,
                                    outcome As String,
                                    details As String,
                                    Optional actorUserIdOverride As Integer? = Nothing,
                                    Optional actorRoleOverride As UserRole? = Nothing)
        Try
            Dim actorId As Integer = If(actorUserIdOverride.HasValue, actorUserIdOverride.Value, UserSession.CurrentUserId)
            Dim actorRole As UserRole = If(actorRoleOverride.HasValue, actorRoleOverride.Value, UserSession.CurrentRole)
            Dim timestampUtc As String = DateTime.UtcNow.ToString("o")
            Dim safeOutcome As String = If(String.Equals(outcome, "ALLOWED", StringComparison.OrdinalIgnoreCase), "ALLOWED", "DENIED")
            Dim safeAction As String = If(String.IsNullOrWhiteSpace(actionType), "UNKNOWN", actionType.Trim().ToUpperInvariant())
            Dim safeDetails As String = SanitizeAuditDetails(details)

            Using conn = GetConnection()
                conn.Open()
                Dim sql As String =
                    "INSERT INTO audit_logs (timestamp_utc, actor_user_id, actor_role, action_type, target_user_id, outcome, details) " &
                    "VALUES (@ts, @actorId, @actorRole, @actionType, @targetId, @outcome, @details);"
                Using cmd As New MySqlCommand(sql, conn)
                    cmd.Parameters.AddWithValue("@ts", timestampUtc)
                    cmd.Parameters.AddWithValue("@actorId", actorId)
                    cmd.Parameters.AddWithValue("@actorRole", UserSession.ToDbRoleString(actorRole))
                    cmd.Parameters.AddWithValue("@actionType", safeAction)
                    If targetUserId.HasValue Then
                        cmd.Parameters.AddWithValue("@targetId", targetUserId.Value)
                    Else
                        cmd.Parameters.AddWithValue("@targetId", DBNull.Value)
                    End If
                    cmd.Parameters.AddWithValue("@outcome", safeOutcome)
                    cmd.Parameters.AddWithValue("@details", safeDetails)
                    cmd.ExecuteNonQuery()
                End Using
            End Using
        Catch ex As Exception
        End Try
    End Sub

    Public Shared Function GetAuditLogs(Optional limit As Integer = 100,
                                        Optional outcomeFilter As String = "ALL",
                                        Optional searchQuery As String = "") As List(Of AuditLogEntry)
        If Not UserSession.HasPermission(Permission.ReadAuditLogs) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Attempted to read audit logs without ReadAuditLogs permission")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to read audit logs.")
        End If

        Dim safeLimit As Integer = Math.Max(1, Math.Min(limit, 500))
        Dim filter As String = If(outcomeFilter, "ALL").Trim().ToUpperInvariant()
        Dim useOutcome As Boolean = (filter = "ALLOWED" OrElse filter = "DENIED")
        Dim q As String = If(searchQuery, "").Trim()
        Dim useSearch As Boolean = Not String.IsNullOrEmpty(q)
        Dim list As New List(Of AuditLogEntry)()

        Dim clauses As New List(Of String)()
        If useOutcome Then clauses.Add("outcome = @outcome")
        If useSearch Then clauses.Add("(actor_role LIKE @q OR action_type LIKE @q OR details LIKE @q OR CAST(actor_user_id AS CHAR) LIKE @q)")
        Dim whereSql As String = If(clauses.Count > 0, "WHERE " & String.Join(" AND ", clauses) & " ", "")

        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT log_id, timestamp_utc, actor_user_id, actor_role, action_type, target_user_id, outcome, details " &
                "FROM audit_logs " & whereSql & "ORDER BY log_id DESC LIMIT @lim;"
            Using cmd As New MySqlCommand(sql, conn)
                If useOutcome Then cmd.Parameters.AddWithValue("@outcome", filter)
                If useSearch Then cmd.Parameters.AddWithValue("@q", $"%{q}%")
                cmd.Parameters.AddWithValue("@lim", safeLimit)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim targetId As Integer? = Nothing
                        If Not IsDBNull(reader("target_user_id")) Then targetId = Convert.ToInt32(reader("target_user_id"))
                        list.Add(New AuditLogEntry(
                            Convert.ToInt32(reader("log_id")),
                            reader("timestamp_utc").ToString(),
                            Convert.ToInt32(reader("actor_user_id")),
                            UserSession.ParseRole(reader("actor_role").ToString()),
                            reader("action_type").ToString(),
                            targetId,
                            reader("outcome").ToString(),
                            If(IsDBNull(reader("details")), "", reader("details").ToString())
                        ))
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function AuthenticateUser(username As String, password As String) As Employee
        Dim emp As Employee = Nothing
        Dim blockedByStatus As Boolean = False
        Dim blockedEmpId As Integer = 0
        Dim blockedRole As UserRole = UserRole.Employee
        Dim blockedStatus As String = ""

        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT a.accountID, a.employeeID, a.username, a.password, a.role, " &
                "e.firstname, e.lastname, e.email, e.contact, e.status, e.employeelevel, " &
                "d.departmentID, d.department_name, j.jobroleID, j.job_title " &
                "FROM account a " &
                "JOIN employees e ON a.employeeID = e.employeeID " &
                "LEFT JOIN department d ON e.departmentID = d.departmentID " &
                "LEFT JOIN job_position j ON e.jobroleID = j.jobroleID " &
                "WHERE a.username = @u LIMIT 1;"

            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@u", username.Trim())
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        Dim dbPassword As String = reader("password").ToString()
                        Dim passwordMatched As Boolean = False

                        If dbPassword.StartsWith("$2") Then
                            Try
                                passwordMatched = BCrypt.Net.BCrypt.Verify(password, dbPassword)
                            Catch ex As Exception
                                passwordMatched = False
                            End Try
                        ElseIf String.Equals(password, dbPassword, StringComparison.Ordinal) Then
                            passwordMatched = True
                        End If

                        If passwordMatched Then
                            Dim parsedRole As UserRole = UserSession.ParseRole(If(IsDBNull(reader("role")), "employee", reader("role").ToString()))
                            Dim empStatus As String = If(IsDBNull(reader("status")), "active", reader("status").ToString()).Trim().ToLowerInvariant()
                            Dim empId As Integer = Convert.ToInt32(reader("employeeID"))

                            ' Offboarding lock: block retired or inactive accounts
                            If empStatus = "retired" OrElse (empStatus <> "active" AndAlso empStatus <> "on leave") Then
                                blockedByStatus = True
                                blockedEmpId = empId
                                blockedRole = parsedRole
                                blockedStatus = empStatus
                            Else
                                emp = New Employee() With {
                                    .EmployeeID = empId,
                                    .DepartmentID = If(IsDBNull(reader("departmentID")), 0, Convert.ToInt32(reader("departmentID"))),
                                    .DepartmentName = If(IsDBNull(reader("department_name")), "General", reader("department_name").ToString()),
                                    .JobRoleID = If(IsDBNull(reader("jobroleID")), 0, Convert.ToInt32(reader("jobroleID"))),
                                    .JobTitle = If(IsDBNull(reader("job_title")), "Employee", reader("job_title").ToString()),
                                    .Role = parsedRole,
                                    .FirstName = If(IsDBNull(reader("firstname")), "", reader("firstname").ToString()),
                                    .LastName = If(IsDBNull(reader("lastname")), "", reader("lastname").ToString()),
                                    .Email = If(IsDBNull(reader("email")), "", reader("email").ToString()),
                                    .Contact = If(IsDBNull(reader("contact")), "", reader("contact").ToString()),
                                    .Status = empStatus,
                                    .EmployeeLevel = If(IsDBNull(reader("employeelevel")), "Fixed", reader("employeelevel").ToString()),
                                    .BaseSalary = 0.0
                                }
                            End If
                        End If
                    End If
                End Using
            End Using

            If blockedByStatus Then
                LogAuditEvent("DENIED_ACCESS", blockedEmpId, "DENIED", $"Sign-in blocked due to account status '{blockedStatus}'", blockedEmpId, blockedRole)
                Throw New UnauthorizedAccessException("Account access is disabled because this employee record is no longer active.")
            End If

            ' Upgrade plaintext seed password to salted BCrypt on first login
            If emp IsNot Nothing Then
                Try
                    Dim checkSql As String = "SELECT password FROM account WHERE employeeID = @eid LIMIT 1;"
                    Dim currentHash As String = ""
                    Using checkCmd As New MySqlCommand(checkSql, conn)
                        checkCmd.Parameters.AddWithValue("@eid", emp.EmployeeID)
                        Dim obj As Object = checkCmd.ExecuteScalar()
                        If obj IsNot Nothing AndAlso Not IsDBNull(obj) Then currentHash = obj.ToString()
                    End Using
                    If Not String.IsNullOrEmpty(currentHash) AndAlso Not currentHash.StartsWith("$2") Then
                        Dim newHash As String = BCrypt.Net.BCrypt.HashPassword(password, workFactor:=10)
                        Using updCmd As New MySqlCommand("UPDATE account SET password = @hp WHERE employeeID = @eid;", conn)
                            updCmd.Parameters.AddWithValue("@hp", newHash)
                            updCmd.Parameters.AddWithValue("@eid", emp.EmployeeID)
                            updCmd.ExecuteNonQuery()
                        End Using
                    End If
                Catch ex As Exception
                End Try
            End If

            ' Load base_salary only for roles allowed to read payroll data
            If emp IsNot Nothing AndAlso (emp.Role = UserRole.Employee OrElse emp.Role = UserRole.HrPayroll) AndAlso emp.JobRoleID > 0 Then
                Using salCmd As New MySqlCommand("SELECT base_salary FROM job_position WHERE jobroleID = @jid LIMIT 1;", conn)
                    salCmd.Parameters.AddWithValue("@jid", emp.JobRoleID)
                    Dim salObj As Object = salCmd.ExecuteScalar()
                    If salObj IsNot Nothing AndAlso Not IsDBNull(salObj) Then emp.BaseSalary = Convert.ToDouble(salObj)
                End Using
            End If
        End Using

        If emp IsNot Nothing Then
            UserSession.Initialize(emp, username)
            LogAuditEvent("LOGIN", emp.EmployeeID, "ALLOWED", $"User authenticated with role {UserSession.ToDbRoleString(emp.Role)}", emp.EmployeeID, emp.Role)
        Else
            LogAuditEvent("LOGIN", Nothing, "DENIED", "Failed login attempt (invalid credentials)", 0, UserRole.Employee)
        End If

        Return emp
    End Function

    Public Shared Function ChangeOwnPassword(currentPassword As String, newPassword As String) As Boolean
        If Not UserSession.IsLoggedIn Then Throw New UnauthorizedAccessException("You must be signed in to change your password.")
        If String.IsNullOrWhiteSpace(newPassword) OrElse newPassword.Length < 6 Then
            Throw New ArgumentException("New password must be at least 6 characters long.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Dim dbPass As String = ""
            Using cmd As New MySqlCommand("SELECT password FROM account WHERE employeeID = @eid LIMIT 1;", conn)
                cmd.Parameters.AddWithValue("@eid", UserSession.CurrentUserId)
                Dim obj = cmd.ExecuteScalar()
                If obj Is Nothing OrElse IsDBNull(obj) Then Return False
                dbPass = obj.ToString()
            End Using

            Dim matched As Boolean = False
            If dbPass.StartsWith("$2") Then
                Try
                    matched = BCrypt.Net.BCrypt.Verify(currentPassword, dbPass)
                Catch ex As Exception
                    matched = False
                End Try
            Else
                matched = String.Equals(currentPassword, dbPass, StringComparison.Ordinal)
            End If

            If Not matched Then
                LogAuditEvent("PASSWORD_CHANGE", UserSession.CurrentUserId, "DENIED", "Current password verification failed")
                Return False
            End If

            Dim hashedNew As String = BCrypt.Net.BCrypt.HashPassword(newPassword, workFactor:=10)
            Using upd As New MySqlCommand("UPDATE account SET password = @hp WHERE employeeID = @eid;", conn)
                upd.Parameters.AddWithValue("@hp", hashedNew)
                upd.Parameters.AddWithValue("@eid", UserSession.CurrentUserId)
                If upd.ExecuteNonQuery() > 0 Then
                    LogAuditEvent("PASSWORD_CHANGE", UserSession.CurrentUserId, "ALLOWED", $"Password changed for employee #{UserSession.CurrentUserId}")
                    Return True
                End If
            End Using
        End Using
        Return False
    End Function

    Public Shared Function SubmitAccountRequest(firstname As String, lastname As String, email As String, contact As String, username As String, password As String) As Boolean
        Dim hashed As String = BCrypt.Net.BCrypt.HashPassword(password.Trim(), workFactor:=10)
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "INSERT INTO account_request (firstname, lastname, email, contact, username, password, status, created_at) " &
                                "VALUES (@fn, @ln, @em, @co, @un, @pw, 'Pending', NOW());"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@fn", firstname.Trim())
                cmd.Parameters.AddWithValue("@ln", lastname.Trim())
                cmd.Parameters.AddWithValue("@em", email.Trim())
                cmd.Parameters.AddWithValue("@co", contact.Trim())
                cmd.Parameters.AddWithValue("@un", username.Trim())
                cmd.Parameters.AddWithValue("@pw", hashed)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Function GetAllUserRoles() As List(Of UserRoleRecord)
        If Not UserSession.HasPermission(Permission.ManageUsers) AndAlso Not UserSession.HasPermission(Permission.AssignRoles) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked user role directory read without ManageUsers/AssignRoles")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to view user role assignments.")
        End If

        Dim list As New List(Of UserRoleRecord)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT e.employeeID, a.username, e.firstname, e.lastname, e.departmentID, d.department_name, j.job_title, a.role " &
                "FROM account a " &
                "JOIN employees e ON a.employeeID = e.employeeID " &
                "LEFT JOIN department d ON e.departmentID = d.departmentID " &
                "LEFT JOIN job_position j ON e.jobroleID = j.jobroleID " &
                "ORDER BY e.employeeID ASC;"
            Using cmd As New MySqlCommand(sql, conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New UserRoleRecord() With {
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .Username = reader("username").ToString(),
                            .FullName = $"{reader("firstname")} {reader("lastname")}".Trim(),
                            .DepartmentID = If(IsDBNull(reader("departmentID")), 0, Convert.ToInt32(reader("departmentID"))),
                            .DepartmentName = If(IsDBNull(reader("department_name")), "General", reader("department_name").ToString()),
                            .JobTitle = If(IsDBNull(reader("job_title")), "Employee", reader("job_title").ToString()),
                            .CurrentRole = UserSession.ParseRole(If(IsDBNull(reader("role")), "employee", reader("role").ToString()))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GetDepartments() As List(Of DepartmentOption)
        Dim list As New List(Of DepartmentOption)()
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT departmentID, department_name FROM department ORDER BY departmentID ASC;", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New DepartmentOption() With {
                            .DepartmentID = Convert.ToInt32(reader("departmentID")),
                            .DepartmentName = reader("department_name").ToString()
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GetJobPositions() As List(Of JobPositionOption)
        Dim list As New List(Of JobPositionOption)()
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT jobroleID, job_title FROM job_position ORDER BY jobroleID ASC;", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New JobPositionOption() With {
                            .JobRoleID = Convert.ToInt32(reader("jobroleID")),
                            .JobTitle = reader("job_title").ToString()
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function UpdateUserDepartment(targetUserId As Integer, newDepartmentId As Integer) As Boolean
        If Not UserSession.HasPermission(Permission.ManageUsers) Then
            LogAuditEvent("DENIED_ACCESS", targetUserId, "DENIED", $"Blocked department update for employee #{targetUserId}")
            Throw New UnauthorizedAccessException("Access denied: Updating departments requires ManageUsers permission.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE employees SET departmentID = @did WHERE employeeID = @eid;", conn)
                cmd.Parameters.AddWithValue("@did", newDepartmentId)
                cmd.Parameters.AddWithValue("@eid", targetUserId)
                Dim updated As Boolean = cmd.ExecuteNonQuery() > 0
                If updated Then LogAuditEvent("UPDATE_DEPARTMENT", targetUserId, "ALLOWED", $"Updated department for employee #{targetUserId} to #{newDepartmentId}")
                Return updated
            End Using
        End Using
    End Function

    Public Shared Function UpdateUserRole(targetUserId As Integer, newRole As UserRole) As Boolean
        If Not UserSession.HasPermission(Permission.AssignRoles) Then
            LogAuditEvent("DENIED_ACCESS", targetUserId, "DENIED", $"Blocked role update attempt for employee #{targetUserId}")
            Throw New UnauthorizedAccessException("Access denied: Assigning roles requires AssignRoles permission.")
        End If

        Dim roleStr As String = UserSession.ToDbRoleString(newRole)
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE account SET role = @role WHERE employeeID = @eid;", conn)
                cmd.Parameters.AddWithValue("@role", roleStr)
                cmd.Parameters.AddWithValue("@eid", targetUserId)
                Dim updated As Boolean = cmd.ExecuteNonQuery() > 0
                If updated Then LogAuditEvent("UPDATE_ROLE", targetUserId, "ALLOWED", $"Updated role for employee #{targetUserId} to {roleStr}")
                Return updated
            End Using
        End Using
    End Function

    Public Shared Function GetAccountRequests() As List(Of AccountRequestItem)
        If Not UserSession.HasPermission(Permission.ManageUsers) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked account request list read without ManageUsers")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to view account requests.")
        End If

        Dim list As New List(Of AccountRequestItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT requestID, firstname, lastname, email, contact, username, status, created_at " &
                "FROM account_request ORDER BY created_at DESC;"
            Using cmd As New MySqlCommand(sql, conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New AccountRequestItem() With {
                            .RequestID = Convert.ToInt32(reader("requestID")),
                            .FullName = $"{reader("firstname")} {reader("lastname")}".Trim(),
                            .Email = reader("email").ToString(),
                            .Contact = reader("contact").ToString(),
                            .Username = reader("username").ToString(),
                            .Status = reader("status").ToString(),
                            .CreatedAt = Convert.ToDateTime(reader("created_at"))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    ' Atomic onboarding transaction for approving an account_request
    Public Shared Function ApproveAccountRequest(requestId As Integer,
                                                 departmentId As Integer,
                                                 jobRoleId As Integer,
                                                 employeeLevel As String,
                                                 assignedRole As UserRole) As Boolean
        If Not UserSession.HasPermission(Permission.ManageUsers) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked account request approval #{requestId}")
            Throw New UnauthorizedAccessException("Access denied: Managing account requests requires ManageUsers permission.")
        End If

        Dim safeLevel As String = If(String.Equals(employeeLevel, "Flexible", StringComparison.OrdinalIgnoreCase), "Flexible", "Fixed")
        Dim newEmpId As Integer = 0
        Dim roleStr As String = UserSession.ToDbRoleString(assignedRole)

        Using conn = GetConnection()
            conn.Open()
            Using tx = conn.BeginTransaction()
                Try
                    Dim fn As String = "", ln As String = "", em As String = "", co As String = "", un As String = "", pw As String = "", status As String = ""
                    Using selCmd As New MySqlCommand("SELECT firstname, lastname, email, contact, username, password, status FROM account_request WHERE requestID = @rid LIMIT 1 FOR UPDATE;", conn, tx)
                        selCmd.Parameters.AddWithValue("@rid", requestId)
                        Using reader = selCmd.ExecuteReader()
                            If Not reader.Read() Then Return False
                            fn = reader("firstname").ToString()
                            ln = reader("lastname").ToString()
                            em = reader("email").ToString()
                            co = reader("contact").ToString()
                            un = reader("username").ToString()
                            pw = reader("password").ToString()
                            status = reader("status").ToString()
                        End Using
                    End Using

                    If Not String.Equals(status, "Pending", StringComparison.OrdinalIgnoreCase) Then
                        tx.Rollback()
                        Throw New InvalidOperationException("Only Pending account requests can be approved.")
                    End If

                    Using updReq As New MySqlCommand("UPDATE account_request SET status = 'Approved', decided_at = NOW() WHERE requestID = @rid;", conn, tx)
                        updReq.Parameters.AddWithValue("@rid", requestId)
                        updReq.ExecuteNonQuery()
                    End Using

                    Dim insEmpSql As String =
                        "INSERT INTO employees (departmentID, jobroleID, firstname, lastname, email, contact, status, employeelevel) " &
                        "VALUES (@did, @jid, @fn, @ln, @em, @co, 'active', @lvl); SELECT LAST_INSERT_ID();"
                    Using insEmp As New MySqlCommand(insEmpSql, conn, tx)
                        insEmp.Parameters.AddWithValue("@did", departmentId)
                        insEmp.Parameters.AddWithValue("@jid", jobRoleId)
                        insEmp.Parameters.AddWithValue("@fn", fn)
                        insEmp.Parameters.AddWithValue("@ln", ln)
                        insEmp.Parameters.AddWithValue("@em", em)
                        insEmp.Parameters.AddWithValue("@co", co)
                        insEmp.Parameters.AddWithValue("@lvl", safeLevel)
                        newEmpId = Convert.ToInt32(insEmp.ExecuteScalar())
                    End Using

                    Dim hashedPw As String = If(pw.StartsWith("$2"), pw, BCrypt.Net.BCrypt.HashPassword(pw, workFactor:=10))
                    Using insAcc As New MySqlCommand("INSERT INTO account (employeeID, username, password, role) VALUES (@eid, @un, @pw, @role);", conn, tx)
                        insAcc.Parameters.AddWithValue("@eid", newEmpId)
                        insAcc.Parameters.AddWithValue("@un", un)
                        insAcc.Parameters.AddWithValue("@pw", hashedPw)
                        insAcc.Parameters.AddWithValue("@role", roleStr)
                        insAcc.ExecuteNonQuery()
                    End Using

                    Dim baseSal As Double = 25000.0
                    Using salCmd As New MySqlCommand("SELECT base_salary FROM job_position WHERE jobroleID = @jid LIMIT 1;", conn, tx)
                        salCmd.Parameters.AddWithValue("@jid", jobRoleId)
                        Dim obj = salCmd.ExecuteScalar()
                        If obj IsNot Nothing AndAlso Not IsDBNull(obj) Then baseSal = Convert.ToDouble(obj)
                    End Using

                    Dim sss As Double = Math.Round(baseSal * 0.045, 2)
                    Dim ph As Double = Math.Round(baseSal * 0.025, 2)
                    Dim pi As Double = 200.0
                    Dim tax As Double = ComputeWithholdingTax(baseSal, sss, ph, pi)
                    Dim net As Double = Math.Round(baseSal - (sss + ph + pi + tax), 2)
                    Dim pStart As New Date(DateTime.Today.Year, DateTime.Today.Month, 1)
                    Dim pEnd As Date = pStart.AddMonths(1).AddDays(-1)

                    Dim insPaySql As String =
                        "INSERT INTO payroll (employeeID, jobroleID, pay_period_start, pay_period_end, sss, philhealth, pagibig, overtime_hours, undertime_hours, gross_pay, withholding_tax, net_pay, status) " &
                        "VALUES (@eid, @jid, @ps, @pe, @sss, @ph, @pi, 0, 0, @gross, @tax, @net, 'Draft');"
                    Using insPay As New MySqlCommand(insPaySql, conn, tx)
                        insPay.Parameters.AddWithValue("@eid", newEmpId)
                        insPay.Parameters.AddWithValue("@jid", jobRoleId)
                        insPay.Parameters.AddWithValue("@ps", pStart.ToString("yyyy-MM-dd"))
                        insPay.Parameters.AddWithValue("@pe", pEnd.ToString("yyyy-MM-dd"))
                        insPay.Parameters.AddWithValue("@sss", sss)
                        insPay.Parameters.AddWithValue("@ph", ph)
                        insPay.Parameters.AddWithValue("@pi", pi)
                        insPay.Parameters.AddWithValue("@gross", baseSal)
                        insPay.Parameters.AddWithValue("@tax", tax)
                        insPay.Parameters.AddWithValue("@net", net)
                        insPay.ExecuteNonQuery()
                    End Using

                    tx.Commit()
                Catch ex As Exception
                    tx.Rollback()
                    Throw
                End Try
            End Using
        End Using

        LogAuditEvent("APPROVE_ACCOUNT_REQUEST", newEmpId, "ALLOWED", $"Approved request #{requestId}; onboarded employee #{newEmpId} with role {roleStr}")
        AddNotification(newEmpId, "Your account has been approved and activated.")
        Return True
    End Function

    Public Shared Function RejectAccountRequest(requestId As Integer) As Boolean
        If Not UserSession.HasPermission(Permission.ManageUsers) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked account request rejection #{requestId}")
            Throw New UnauthorizedAccessException("Access denied: Managing account requests requires ManageUsers permission.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE account_request SET status = 'Rejected', decided_at = NOW() WHERE requestID = @rid;", conn)
                cmd.Parameters.AddWithValue("@rid", requestId)
                Dim ok As Boolean = cmd.ExecuteNonQuery() > 0
                If ok Then LogAuditEvent("ACCOUNT_REQUEST", Nothing, "ALLOWED", $"Rejected account request #{requestId}")
                Return ok
            End Using
        End Using
    End Function

    Public Shared Function GetEmployeeProfile(employeeId As Integer) As Employee
        Dim includeSalary As Boolean = CanReadSalaryFor(employeeId)

        Using conn = GetConnection()
            conn.Open()
            Dim salaryColumn As String = If(includeSalary, ", j.base_salary", "")
            Dim sql As String = "SELECT e.employeeID, e.firstname, e.lastname, e.email, e.contact, e.status, e.employeelevel, " &
                                "d.departmentID, d.department_name, j.jobroleID, j.job_title" & salaryColumn & ", a.role " &
                                "FROM employees e " &
                                "LEFT JOIN department d ON e.departmentID = d.departmentID " &
                                "LEFT JOIN job_position j ON e.jobroleID = j.jobroleID " &
                                "LEFT JOIN account a ON e.employeeID = a.employeeID " &
                                "WHERE e.employeeID = @eid LIMIT 1;"

            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        Return New Employee() With {
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .DepartmentID = If(IsDBNull(reader("departmentID")), 0, Convert.ToInt32(reader("departmentID"))),
                            .DepartmentName = If(IsDBNull(reader("department_name")), "General", reader("department_name").ToString()),
                            .JobRoleID = If(IsDBNull(reader("jobroleID")), 0, Convert.ToInt32(reader("jobroleID"))),
                            .JobTitle = If(IsDBNull(reader("job_title")), "Employee", reader("job_title").ToString()),
                            .Role = UserSession.ParseRole(If(IsDBNull(reader("role")), "employee", reader("role").ToString())),
                            .FirstName = If(IsDBNull(reader("firstname")), "", reader("firstname").ToString()),
                            .LastName = If(IsDBNull(reader("lastname")), "", reader("lastname").ToString()),
                            .Email = If(IsDBNull(reader("email")), "", reader("email").ToString()),
                            .Contact = If(IsDBNull(reader("contact")), "", reader("contact").ToString()),
                            .Status = If(IsDBNull(reader("status")), "active", reader("status").ToString()),
                            .EmployeeLevel = If(IsDBNull(reader("employeelevel")), "Fixed", reader("employeelevel").ToString()),
                            .BaseSalary = If(includeSalary AndAlso Not IsDBNull(reader("base_salary")), Convert.ToDouble(reader("base_salary")), 0.0)
                        }
                    End If
                End Using
            End Using
        End Using
        Return Nothing
    End Function

    Public Shared Function UpdateEmployeeDetails(employeeId As Integer, firstName As String, lastName As String, email As String, contact As String) As Boolean
        If Not UserSession.IsOwnerOrHasPermission(employeeId, Permission.ManageUsers) Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked profile update for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You can only edit your own profile.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE employees SET firstname = @fn, lastname = @ln, email = @em, contact = @ct WHERE employeeID = @eid;", conn)
                cmd.Parameters.AddWithValue("@fn", firstName.Trim())
                cmd.Parameters.AddWithValue("@ln", lastName.Trim())
                cmd.Parameters.AddWithValue("@em", email.Trim())
                cmd.Parameters.AddWithValue("@ct", contact.Trim())
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Private Shared Function GetDepartmentManagerId(deptId As Integer) As Integer
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT employeeID FROM department WHERE departmentID = @did LIMIT 1;", conn)
                cmd.Parameters.AddWithValue("@did", deptId)
                Dim obj = cmd.ExecuteScalar()
                If obj IsNot Nothing AndAlso Not IsDBNull(obj) Then Return Convert.ToInt32(obj)
            End Using
        End Using
        Return 0
    End Function

    Private Shared Function GetEmployeeDepartmentId(employeeId As Integer) As Integer
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT departmentID FROM employees WHERE employeeID = @eid LIMIT 1;", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Dim obj = cmd.ExecuteScalar()
                If obj IsNot Nothing AndAlso Not IsDBNull(obj) Then Return Convert.ToInt32(obj)
            End Using
        End Using
        Return 0
    End Function

    Public Shared Function HasApprovedLeaveOnDate(employeeId As Integer, targetDate As Date) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT COUNT(*) FROM leave_request " &
                "WHERE employeeID = @eid AND status = 'Approved' AND @dt BETWEEN date_from AND date_to;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                cmd.Parameters.AddWithValue("@dt", targetDate.ToString("yyyy-MM-dd"))
                Return Convert.ToInt64(cmd.ExecuteScalar()) > 0
            End Using
        End Using
    End Function

    Public Shared Function HasOverlappingSchedule(employeeId As Integer,
                                                    targetDate As Date,
                                                    startTime As TimeSpan,
                                                    hours As Integer,
                                                    Optional excludeScheduleId As Integer = 0) As Boolean
        Dim newStart As Double = startTime.TotalMinutes
        Dim newEnd As Double = newStart + (hours * 60.0)

        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT scheduleID, time, no_of_hours FROM schedule " &
                "WHERE employeeID = @eid AND date = @dt AND scheduleID <> @ex;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                cmd.Parameters.AddWithValue("@dt", targetDate.ToString("yyyy-MM-dd"))
                cmd.Parameters.AddWithValue("@ex", excludeScheduleId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim existingStart As Double = reader.GetTimeSpan(reader.GetOrdinal("time")).TotalMinutes
                        Dim existingEnd As Double = existingStart + (Convert.ToInt32(reader("no_of_hours")) * 60.0)
                        If newStart < existingEnd AndAlso newEnd > existingStart Then
                            Return True
                        End If
                    End While
                End Using
            End Using
        End Using
        Return False
    End Function

    Public Shared Function ScheduleExists(targetEmployeeId As Integer, schedDate As Date) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT COUNT(*) FROM schedule WHERE employeeID = @eid AND date = @dt;", conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                cmd.Parameters.AddWithValue("@dt", schedDate.ToString("yyyy-MM-dd"))
                Return Convert.ToInt64(cmd.ExecuteScalar()) > 0
            End Using
        End Using
    End Function

    Public Shared Function GetPerformance(employeeId As Integer) As (Rating As Integer, Review As String)
        Dim allowed As Boolean = (employeeId = UserSession.CurrentUserId) OrElse
                                 (UserSession.HasPermission(Permission.ReadTeamSchedules) AndAlso UserSession.IsSameDepartment(GetEmployeeDepartmentId(employeeId)))
        If Not allowed Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked performance summary read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's performance summary.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT performance_rating, performance_review FROM performance WHERE employeeID = @eid ORDER BY performanceID DESC LIMIT 1;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        Return (If(IsDBNull(reader("performance_rating")), 5, Convert.ToInt32(reader("performance_rating"))),
                                If(IsDBNull(reader("performance_review")), "", reader("performance_review").ToString()))
                    End If
                End Using
            End Using
        End Using
        Return (0, "No performance evaluation recorded yet.")
    End Function

    Public Shared Function GetPerformanceHistory(employeeId As Integer) As List(Of PerformanceReviewRow)
        Dim allowed As Boolean = (employeeId = UserSession.CurrentUserId) OrElse
                                 (UserSession.HasPermission(Permission.ReadTeamSchedules) AndAlso UserSession.IsSameDepartment(GetEmployeeDepartmentId(employeeId)))
        If Not allowed Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked performance history read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's performance evaluations.")
        End If

        Dim list As New List(Of PerformanceReviewRow)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT performanceID, employeeID, performance_rating, performance_review FROM performance WHERE employeeID = @eid ORDER BY performanceID DESC;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New PerformanceReviewRow() With {
                            .PerformanceID = Convert.ToInt32(reader("performanceID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .Rating = Convert.ToInt32(reader("performance_rating")),
                            .ReviewText = reader("performance_review").ToString()
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function AddPerformanceReview(targetEmployeeId As Integer, rating As Integer, reviewText As String) As Boolean
        If Not UserSession.HasPermission(Permission.ReadTeamSchedules) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked performance review creation for employee #{targetEmployeeId}")
            Throw New UnauthorizedAccessException("Access denied: Manager role required.")
        End If

        Dim targetDeptId As Integer = GetEmployeeDepartmentId(targetEmployeeId)
        If Not UserSession.IsSameDepartment(targetDeptId) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked cross-department performance review for employee #{targetEmployeeId}")
            Throw New UnauthorizedAccessException("Access denied: You can only evaluate employees in your own department.")
        End If

        Dim safeRating As Integer = Math.Max(1, Math.Min(5, rating))
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "INSERT INTO performance (employeeID, performance_rating, performance_review) VALUES (@eid, @rt, @rv);"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                cmd.Parameters.AddWithValue("@rt", safeRating)
                cmd.Parameters.AddWithValue("@rv", reviewText.Trim())
                Dim ok As Boolean = cmd.ExecuteNonQuery() > 0
                If ok Then
                    LogAuditEvent("PERFORMANCE_REVIEW", targetEmployeeId, "ALLOWED", $"Recorded performance evaluation ({safeRating}/5) for employee #{targetEmployeeId}")
                    AddNotification(targetEmployeeId, $"A new performance evaluation ({safeRating}/5) has been posted to your profile.")
                End If
                Return ok
            End Using
        End Using
    End Function

    Public Shared Function GetTodayAttendance(employeeId As Integer) As AttendanceItem
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT attendanceID, employeeID, date, timein, timeout FROM attendance WHERE employeeID = @eid AND date = CURDATE() ORDER BY attendanceID DESC LIMIT 1;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        Dim item As New AttendanceItem() With {
                            .AttendanceID = Convert.ToInt32(reader("attendanceID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .RecordDate = Convert.ToDateTime(reader("date"))
                        }
                        If Not IsDBNull(reader("timein")) Then item.TimeIn = reader.GetTimeSpan(reader.GetOrdinal("timein"))
                        If Not IsDBNull(reader("timeout")) Then item.TimeOut = reader.GetTimeSpan(reader.GetOrdinal("timeout"))
                        Return item
                    End If
                End Using
            End Using
        End Using
        Return Nothing
    End Function

    Public Shared Function ClockIn(employeeId As Integer) As Boolean
        If employeeId <> UserSession.CurrentUserId Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked clock-in attempt for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You can only clock in for your own account.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Using checkCmd As New MySqlCommand("SELECT COUNT(*) FROM attendance WHERE employeeID = @eid AND date = CURDATE();", conn)
                checkCmd.Parameters.AddWithValue("@eid", employeeId)
                If Convert.ToInt64(checkCmd.ExecuteScalar()) > 0 Then Return False
            End Using

            Using cmd As New MySqlCommand("INSERT INTO attendance (employeeID, date, timein, timeout) VALUES (@eid, CURDATE(), CURTIME(), NULL);", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Dim res As Boolean = cmd.ExecuteNonQuery() > 0
                If res Then AddNotification(employeeId, $"You clocked in today at {DateTime.Now:hh:mm tt}.")
                Return res
            End Using
        End Using
    End Function

    Public Shared Function ClockOut(employeeId As Integer) As Boolean
        If employeeId <> UserSession.CurrentUserId Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked clock-out attempt for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You can only clock out for your own account.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE attendance SET timeout = CURTIME() WHERE employeeID = @eid AND date = CURDATE() AND (timeout IS NULL OR timeout = '00:00:00') ORDER BY attendanceID DESC LIMIT 1;", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Dim res As Boolean = cmd.ExecuteNonQuery() > 0
                If res Then AddNotification(employeeId, $"You clocked out today at {DateTime.Now:hh:mm tt}.")
                Return res
            End Using
        End Using
    End Function

    Public Shared Function GetAttendanceRecords(employeeId As Integer) As List(Of AttendanceItem)
        Dim allowed As Boolean = (employeeId = UserSession.CurrentUserId) OrElse
                                 (UserSession.HasPermission(Permission.ReadTeamSchedules) AndAlso UserSession.IsSameDepartment(GetEmployeeDepartmentId(employeeId)))
        If Not allowed Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked attendance history read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's attendance records.")
        End If

        Dim list As New List(Of AttendanceItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT a.attendanceID, a.employeeID, a.date, a.timein, a.timeout, COALESCE(s.no_of_hours, 8) as schedHours " &
                "FROM attendance a " &
                "LEFT JOIN schedule s ON a.employeeID = s.employeeID AND a.date = s.date " &
                "WHERE a.employeeID = @eid ORDER BY a.date DESC, a.attendanceID DESC LIMIT 60;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim item As New AttendanceItem() With {
                            .AttendanceID = Convert.ToInt32(reader("attendanceID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .RecordDate = Convert.ToDateTime(reader("date")),
                            .ScheduledHours = Convert.ToDouble(reader("schedHours"))
                        }
                        If Not IsDBNull(reader("timein")) Then item.TimeIn = reader.GetTimeSpan(reader.GetOrdinal("timein"))
                        If Not IsDBNull(reader("timeout")) Then item.TimeOut = reader.GetTimeSpan(reader.GetOrdinal("timeout"))

                        If item.TimeOut.HasValue AndAlso item.TimeOut.Value.TotalSeconds > 0 Then
                            Dim hrs As Double = item.HoursWorked
                            If hrs >= item.ScheduledHours - 0.25 AndAlso hrs <= item.ScheduledHours + 0.25 Then
                                item.Status = "On Time"
                            ElseIf hrs > item.ScheduledHours + 0.25 Then
                                item.Status = "Overtime"
                            Else
                                item.Status = "Undertime"
                            End If
                        ElseIf item.TimeIn.HasValue Then
                            item.Status = "On Time"
                        Else
                            item.Status = "Absent"
                        End If
                        list.Add(item)
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function SubmitAttendanceCorrection(attendanceId As Integer,
                                                      employeeId As Integer,
                                                      reqIn As TimeSpan?,
                                                      reqOut As TimeSpan?,
                                                      reason As String) As Boolean
        If employeeId <> UserSession.CurrentUserId Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked correction request submission for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You can only submit correction requests for your own attendance.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "INSERT INTO attendance_correction (attendanceID, employeeID, requested_timein, requested_timeout, reason, status, created_at) " &
                "VALUES (@aid, @eid, @tin, @tout, @rs, 'Pending', NOW());"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@aid", attendanceId)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                If reqIn.HasValue Then cmd.Parameters.AddWithValue("@tin", reqIn.Value.ToString()) Else cmd.Parameters.AddWithValue("@tin", DBNull.Value)
                If reqOut.HasValue Then cmd.Parameters.AddWithValue("@tout", reqOut.Value.ToString()) Else cmd.Parameters.AddWithValue("@tout", DBNull.Value)
                cmd.Parameters.AddWithValue("@rs", reason.Trim())
                Dim ok As Boolean = cmd.ExecuteNonQuery() > 0
                If ok Then
                    Dim mgrId As Integer = GetDepartmentManagerId(UserSession.CurrentDepartmentId)
                    If mgrId > 0 Then AddNotification(mgrId, $"Employee #{employeeId} submitted an attendance correction request.")
                End If
                Return ok
            End Using
        End Using
    End Function

    Public Shared Function GetTeamAttendanceCorrections(deptId As Integer) As List(Of AttendanceCorrectionRow)
        If Not UserSession.HasPermission(Permission.ReadTeamSchedules) OrElse Not UserSession.IsSameDepartment(deptId) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked team attendance corrections read for department #{deptId}")
            Throw New UnauthorizedAccessException("Access denied: You can only view correction requests for your own department.")
        End If

        Dim list As New List(Of AttendanceCorrectionRow)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT c.correctionID, c.attendanceID, c.employeeID, e.firstname, e.lastname, a.date, " &
                "c.requested_timein, c.requested_timeout, c.reason, c.status, c.created_at " &
                "FROM attendance_correction c " &
                "JOIN attendance a ON c.attendanceID = a.attendanceID " &
                "JOIN employees e ON c.employeeID = e.employeeID " &
                "WHERE e.departmentID = @did ORDER BY c.created_at DESC;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@did", deptId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim row As New AttendanceCorrectionRow() With {
                            .CorrectionID = Convert.ToInt32(reader("correctionID")),
                            .AttendanceID = Convert.ToInt32(reader("attendanceID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .EmployeeName = $"{reader("firstname")} {reader("lastname")}".Trim(),
                            .RecordDate = Convert.ToDateTime(reader("date")),
                            .Reason = reader("reason").ToString(),
                            .Status = reader("status").ToString(),
                            .CreatedAt = Convert.ToDateTime(reader("created_at"))
                        }
                        If Not IsDBNull(reader("requested_timein")) Then row.RequestedTimeIn = reader.GetTimeSpan(reader.GetOrdinal("requested_timein"))
                        If Not IsDBNull(reader("requested_timeout")) Then row.RequestedTimeOut = reader.GetTimeSpan(reader.GetOrdinal("requested_timeout"))
                        list.Add(row)
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function DecideAttendanceCorrection(correctionId As Integer, approve As Boolean) As Boolean
        If Not UserSession.HasPermission(Permission.ReadTeamSchedules) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked attendance correction decision #{correctionId}")
            Throw New UnauthorizedAccessException("Access denied: Manager role required.")
        End If

        Dim targetEmpId As Integer = 0
        Dim newStatus As String = If(approve, "Approved", "Rejected")

        Using conn = GetConnection()
            conn.Open()
            Using tx = conn.BeginTransaction()
                Try
                    Dim attId As Integer = 0
                    Dim deptId As Integer = 0
                    Dim reqIn As Object = Nothing
                    Dim reqOut As Object = Nothing

                    Dim sql As String =
                        "SELECT c.attendanceID, c.employeeID, e.departmentID, c.requested_timein, c.requested_timeout " &
                        "FROM attendance_correction c JOIN employees e ON c.employeeID = e.employeeID " &
                        "WHERE c.correctionID = @cid LIMIT 1 FOR UPDATE;"
                    Using cmd As New MySqlCommand(sql, conn, tx)
                        cmd.Parameters.AddWithValue("@cid", correctionId)
                        Using reader = cmd.ExecuteReader()
                            If Not reader.Read() Then Return False
                            attId = Convert.ToInt32(reader("attendanceID"))
                            targetEmpId = Convert.ToInt32(reader("employeeID"))
                            deptId = Convert.ToInt32(reader("departmentID"))
                            reqIn = reader("requested_timein")
                            reqOut = reader("requested_timeout")
                        End Using
                    End Using

                    If Not UserSession.IsSameDepartment(deptId) Then
                        tx.Rollback()
                        LogAuditEvent("DENIED_ACCESS", targetEmpId, "DENIED", $"Blocked cross-department attendance correction #{correctionId}")
                        Throw New UnauthorizedAccessException("Access denied: You can only decide requests for your own department.")
                    End If

                    Using updCorr As New MySqlCommand("UPDATE attendance_correction SET status = @st, decided_at = NOW() WHERE correctionID = @cid;", conn, tx)
                        updCorr.Parameters.AddWithValue("@st", newStatus)
                        updCorr.Parameters.AddWithValue("@cid", correctionId)
                        updCorr.ExecuteNonQuery()
                    End Using

                    If approve Then
                        If reqIn IsNot Nothing AndAlso Not IsDBNull(reqIn) Then
                            Using updIn As New MySqlCommand("UPDATE attendance SET timein = @tin WHERE attendanceID = @aid;", conn, tx)
                                updIn.Parameters.AddWithValue("@tin", reqIn)
                                updIn.Parameters.AddWithValue("@aid", attId)
                                updIn.ExecuteNonQuery()
                            End Using
                        End If
                        If reqOut IsNot Nothing AndAlso Not IsDBNull(reqOut) Then
                            Using updOut As New MySqlCommand("UPDATE attendance SET timeout = @tout WHERE attendanceID = @aid;", conn, tx)
                                updOut.Parameters.AddWithValue("@tout", reqOut)
                                updOut.Parameters.AddWithValue("@aid", attId)
                                updOut.ExecuteNonQuery()
                            End Using
                        End If
                    End If

                    tx.Commit()
                Catch ex As Exception
                    tx.Rollback()
                    Throw
                End Try
            End Using
        End Using

        LogAuditEvent("ATTENDANCE_CORRECTION", targetEmpId, "ALLOWED", $"{newStatus} attendance correction #{correctionId}")
        AddNotification(targetEmpId, $"Your attendance correction request #{correctionId} was {newStatus}.")
        Return True
    End Function

    Public Shared Function GetDepartmentEmployees(deptId As Integer) As List(Of TeamMemberRow)
        If Not UserSession.HasPermission(Permission.ReadTeamSchedules) OrElse Not UserSession.IsSameDepartment(deptId) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked department roster read for department #{deptId}")
            Throw New UnauthorizedAccessException("Access denied: You can only view employees in your own department.")
        End If

        Dim list As New List(Of TeamMemberRow)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT e.employeeID, e.firstname, e.lastname, e.departmentID, j.job_title, e.status " &
                "FROM employees e LEFT JOIN job_position j ON e.jobroleID = j.jobroleID " &
                "WHERE e.departmentID = @did ORDER BY e.employeeID ASC;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@did", deptId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New TeamMemberRow() With {
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .FullName = $"{reader("firstname")} {reader("lastname")}".Trim(),
                            .DepartmentID = Convert.ToInt32(reader("departmentID")),
                            .JobTitle = If(IsDBNull(reader("job_title")), "Employee", reader("job_title").ToString()),
                            .Status = If(IsDBNull(reader("status")), "active", reader("status").ToString())
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GetUpcomingSchedules(employeeId As Integer) As List(Of ScheduleItem)
        Dim allowed As Boolean = (employeeId = UserSession.CurrentUserId) OrElse
                                 (UserSession.HasPermission(Permission.ReadTeamSchedules) AndAlso UserSession.IsSameDepartment(GetEmployeeDepartmentId(employeeId)))
        If Not allowed Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked schedule read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's schedule.")
        End If

        Dim list As New List(Of ScheduleItem)()
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT scheduleID, employeeID, date, time, no_of_hours FROM schedule WHERE employeeID = @eid ORDER BY date DESC LIMIT 60;", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New ScheduleItem() With {
                            .ScheduleID = Convert.ToInt32(reader("scheduleID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .SchedDate = Convert.ToDateTime(reader("date")),
                            .SchedTime = reader.GetTimeSpan(reader.GetOrdinal("time")),
                            .NoOfHours = Convert.ToInt32(reader("no_of_hours"))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GetTeamSchedules(deptId As Integer) As List(Of ScheduleItem)
        If Not UserSession.HasPermission(Permission.ReadTeamSchedules) OrElse Not UserSession.IsSameDepartment(deptId) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked team schedule read for department #{deptId}")
            Throw New UnauthorizedAccessException("Access denied: You can only view schedules for your own department.")
        End If

        Dim list As New List(Of ScheduleItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT s.scheduleID, s.employeeID, s.date, s.time, s.no_of_hours " &
                "FROM schedule s JOIN employees e ON s.employeeID = e.employeeID " &
                "WHERE e.departmentID = @did ORDER BY s.date DESC LIMIT 100;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@did", deptId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New ScheduleItem() With {
                            .ScheduleID = Convert.ToInt32(reader("scheduleID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .SchedDate = Convert.ToDateTime(reader("date")),
                            .SchedTime = reader.GetTimeSpan(reader.GetOrdinal("time")),
                            .NoOfHours = Convert.ToInt32(reader("no_of_hours"))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function AssignShift(targetEmployeeId As Integer, schedDate As Date, schedTime As TimeSpan, hours As Integer) As Boolean
        If Not UserSession.HasPermission(Permission.AssignTeamShifts) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked shift assignment without AssignTeamShifts for employee #{targetEmployeeId}")
            Throw New UnauthorizedAccessException("Access denied: Assigning shifts requires AssignTeamShifts permission.")
        End If

        Dim targetDeptId As Integer = GetEmployeeDepartmentId(targetEmployeeId)
        If Not UserSession.IsSameDepartment(targetDeptId) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked cross-department shift assignment for employee #{targetEmployeeId} (dept #{targetDeptId})")
            Throw New UnauthorizedAccessException("Access denied: Managers can only assign shifts within their own department.")
        End If

        If HasApprovedLeaveOnDate(targetEmployeeId, schedDate) Then
            Throw New InvalidOperationException($"Cannot assign a shift on {schedDate:MMM dd, yyyy}: the employee has an approved leave on that date.")
        End If

        If HasOverlappingSchedule(targetEmployeeId, schedDate, schedTime, hours) Then
            Throw New InvalidOperationException($"Shift conflict on {schedDate:MMM dd, yyyy}: employee #{targetEmployeeId} already has an overlapping shift.")
        End If

        Dim success As Boolean = UpsertScheduleRecord(targetEmployeeId, schedDate, schedTime, hours)
        If success Then
            LogAuditEvent("ASSIGN_SHIFT", targetEmployeeId, "ALLOWED", $"Assigned {hours}-hour shift on {schedDate:yyyy-MM-dd} for employee #{targetEmployeeId}")
        End If
        Return success
    End Function

    Public Shared Function RegisterSchedule(employeeId As Integer, schedDate As Date, schedTime As TimeSpan, hours As Integer) As Boolean
        If employeeId <> UserSession.CurrentUserId Then Return AssignShift(employeeId, schedDate, schedTime, hours)

        If HasApprovedLeaveOnDate(employeeId, schedDate) Then
            Throw New InvalidOperationException($"Cannot register a shift on {schedDate:MMM dd, yyyy}: you have an approved leave on that date.")
        End If

        If HasOverlappingSchedule(employeeId, schedDate, schedTime, hours) Then
            Throw New InvalidOperationException($"Shift conflict on {schedDate:MMM dd, yyyy}: you already have an overlapping shift.")
        End If

        Return UpsertScheduleRecord(employeeId, schedDate, schedTime, hours)
    End Function

    Private Shared Function UpsertScheduleRecord(employeeId As Integer, schedDate As Date, schedTime As TimeSpan, hours As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim existingId As Object = Nothing
            Using checkCmd As New MySqlCommand("SELECT scheduleID FROM schedule WHERE employeeID = @eid AND date = @dt LIMIT 1;", conn)
                checkCmd.Parameters.AddWithValue("@eid", employeeId)
                checkCmd.Parameters.AddWithValue("@dt", schedDate.ToString("yyyy-MM-dd"))
                existingId = checkCmd.ExecuteScalar()
            End Using

            If existingId IsNot Nothing AndAlso Not IsDBNull(existingId) Then
                Using updCmd As New MySqlCommand("UPDATE schedule SET time = @tm, no_of_hours = @noh WHERE scheduleID = @sid;", conn)
                    updCmd.Parameters.AddWithValue("@tm", schedTime.ToString())
                    updCmd.Parameters.AddWithValue("@noh", hours)
                    updCmd.Parameters.AddWithValue("@sid", existingId)
                    Dim uRes As Boolean = updCmd.ExecuteNonQuery() > 0
                    If uRes Then AddNotification(employeeId, $"Your work schedule for {schedDate:MMM dd, yyyy} was updated to {DateTime.Today.Add(schedTime):hh:mm tt} ({hours} hours).")
                    Return uRes
                End Using
            Else
                Using insCmd As New MySqlCommand("INSERT INTO schedule (employeeID, date, time, no_of_hours) VALUES (@eid, @dt, @tm, @noh);", conn)
                    insCmd.Parameters.AddWithValue("@eid", employeeId)
                    insCmd.Parameters.AddWithValue("@dt", schedDate.ToString("yyyy-MM-dd"))
                    insCmd.Parameters.AddWithValue("@tm", schedTime.ToString())
                    insCmd.Parameters.AddWithValue("@noh", hours)
                    Dim iRes As Boolean = insCmd.ExecuteNonQuery() > 0
                    If iRes Then AddNotification(employeeId, $"New work schedule assigned for {schedDate:MMM dd, yyyy}: {DateTime.Today.Add(schedTime):hh:mm tt} ({hours} hours).")
                    Return iRes
                End Using
            End If
        End Using
    End Function

    Public Shared Function GetAvailableScheduleTemplates() As List(Of ScheduleTemplateItem)
        Dim list As New List(Of ScheduleTemplateItem)()
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT templateID, label, start_time, no_of_hours FROM schedule_template ORDER BY templateID;", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New ScheduleTemplateItem() With {
                            .TemplateID = Convert.ToInt32(reader("templateID")),
                            .Label = reader("label").ToString(),
                            .StartTime = reader.GetTimeSpan(reader.GetOrdinal("start_time")),
                            .NoOfHours = Convert.ToInt32(reader("no_of_hours"))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function SubmitLeaveRequest(employeeId As Integer, leaveType As String, dateFrom As Date, dateTo As Date, reason As String) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "INSERT INTO leave_request (employeeID, leave_type, date_from, date_to, reason, status, created_at) " &
                                "VALUES (@eid, @lt, @df, @dt, @rs, 'Pending', NOW());"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                cmd.Parameters.AddWithValue("@lt", leaveType)
                cmd.Parameters.AddWithValue("@df", dateFrom.ToString("yyyy-MM-dd"))
                cmd.Parameters.AddWithValue("@dt", dateTo.ToString("yyyy-MM-dd"))
                cmd.Parameters.AddWithValue("@rs", reason.Trim())
                Dim res As Boolean = cmd.ExecuteNonQuery() > 0
                If res Then
                    AddNotification(employeeId, $"Your {leaveType} leave request for {dateFrom:MMM dd} - {dateTo:MMM dd, yyyy} was submitted.")
                    Dim mgrId As Integer = GetDepartmentManagerId(GetEmployeeDepartmentId(employeeId))
                    If mgrId > 0 AndAlso mgrId <> employeeId Then
                        AddNotification(mgrId, $"Employee #{employeeId} submitted a {leaveType} leave request ({dateFrom:MMM dd} - {dateTo:MMM dd, yyyy}).")
                    End If
                End If
                Return res
            End Using
        End Using
    End Function

    Public Shared Function GetLeaveRequests(employeeId As Integer) As List(Of LeaveRequestItem)
        Dim allowed As Boolean = (employeeId = UserSession.CurrentUserId) OrElse
                                 (UserSession.HasPermission(Permission.ApproveLeaveRequests) AndAlso UserSession.IsSameDepartment(GetEmployeeDepartmentId(employeeId)))
        If Not allowed Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked leave history read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's leave requests.")
        End If

        Dim list As New List(Of LeaveRequestItem)()
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT leaveID, employeeID, leave_type, date_from, date_to, reason, status, created_at FROM leave_request WHERE employeeID = @eid ORDER BY created_at DESC;", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New LeaveRequestItem() With {
                            .LeaveID = Convert.ToInt32(reader("leaveID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .LeaveType = reader("leave_type").ToString(),
                            .DateFrom = Convert.ToDateTime(reader("date_from")),
                            .DateTo = Convert.ToDateTime(reader("date_to")),
                            .Reason = reader("reason").ToString(),
                            .Status = reader("status").ToString(),
                            .CreatedAt = Convert.ToDateTime(reader("created_at"))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GetTeamLeaveRequests(deptId As Integer) As List(Of TeamLeaveRequestRow)
        If Not UserSession.HasPermission(Permission.ApproveLeaveRequests) OrElse Not UserSession.IsSameDepartment(deptId) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked team leave read for department #{deptId}")
            Throw New UnauthorizedAccessException("Access denied: You can only view leave requests for your own department.")
        End If

        Dim list As New List(Of TeamLeaveRequestRow)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT l.leaveID, l.employeeID, e.firstname, e.lastname, l.leave_type, l.date_from, l.date_to, l.reason, l.status " &
                "FROM leave_request l JOIN employees e ON l.employeeID = e.employeeID " &
                "WHERE e.departmentID = @did ORDER BY l.created_at DESC;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@did", deptId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New TeamLeaveRequestRow() With {
                            .LeaveID = Convert.ToInt32(reader("leaveID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .EmployeeName = $"{reader("firstname")} {reader("lastname")}".Trim(),
                            .LeaveType = reader("leave_type").ToString(),
                            .DateFrom = Convert.ToDateTime(reader("date_from")),
                            .DateTo = Convert.ToDateTime(reader("date_to")),
                            .Reason = reader("reason").ToString(),
                            .Status = reader("status").ToString()
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function DecideLeaveRequest(leaveId As Integer, approve As Boolean) As Boolean
        If Not UserSession.HasPermission(Permission.ApproveLeaveRequests) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked leave decision #{leaveId} without ApproveLeaveRequests")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to approve leave requests.")
        End If

        Dim targetEmpId As Integer = 0
        Dim targetDeptId As Integer = 0
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT l.employeeID, e.departmentID FROM leave_request l JOIN employees e ON l.employeeID = e.employeeID WHERE l.leaveID = @lid LIMIT 1;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@lid", leaveId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        targetEmpId = Convert.ToInt32(reader("employeeID"))
                        targetDeptId = Convert.ToInt32(reader("departmentID"))
                    End If
                End Using
            End Using

            If targetEmpId = 0 Then Return False
            If Not UserSession.IsSameDepartment(targetDeptId) Then
                LogAuditEvent("DENIED_ACCESS", targetEmpId, "DENIED", $"Blocked cross-department leave decision #{leaveId} (dept #{targetDeptId})")
                Throw New UnauthorizedAccessException("Access denied: You can only decide leave requests for your own department.")
            End If

            Dim newStatus As String = If(approve, "Approved", "Rejected")
            Using updCmd As New MySqlCommand("UPDATE leave_request SET status = @st, decided_at = NOW() WHERE leaveID = @lid;", conn)
                updCmd.Parameters.AddWithValue("@st", newStatus)
                updCmd.Parameters.AddWithValue("@lid", leaveId)
                Dim ok As Boolean = updCmd.ExecuteNonQuery() > 0
                If ok Then
                    LogAuditEvent("LEAVE_DECISION", targetEmpId, "ALLOWED", $"{newStatus} leave request #{leaveId} for employee #{targetEmpId}")
                    AddNotification(targetEmpId, $"Your leave request #{leaveId} was {newStatus} by your department manager.")
                End If
                Return ok
            End Using
        End Using
    End Function

    Public Shared Function GetPayrollPeriods(employeeId As Integer) As List(Of PayrollPeriodItem)
        If Not CanReadSalaryFor(employeeId) Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked payroll history read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's payroll history.")
        End If

        Dim list As New List(Of PayrollPeriodItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT p.payID, p.employeeID, p.pay_period_start, p.pay_period_end, j.base_salary, " &
                "p.overtime_hours, p.undertime_hours, p.gross_pay, p.sss, p.philhealth, p.pagibig, " &
                "p.withholding_tax, p.net_pay, p.status " &
                "FROM payroll p LEFT JOIN job_position j ON p.jobroleID = j.jobroleID " &
                "WHERE p.employeeID = @eid ORDER BY p.pay_period_start DESC, p.payID DESC;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New PayrollPeriodItem() With {
                            .PayID = Convert.ToInt32(reader("payID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .PeriodStart = Convert.ToDateTime(reader("pay_period_start")),
                            .PeriodEnd = Convert.ToDateTime(reader("pay_period_end")),
                            .BasicSalary = If(IsDBNull(reader("base_salary")), 0.0, Convert.ToDouble(reader("base_salary"))),
                            .OvertimeHours = If(IsDBNull(reader("overtime_hours")), 0.0, Convert.ToDouble(reader("overtime_hours"))),
                            .UndertimeHours = If(IsDBNull(reader("undertime_hours")), 0.0, Convert.ToDouble(reader("undertime_hours"))),
                            .GrossPay = If(IsDBNull(reader("gross_pay")), 0.0, Convert.ToDouble(reader("gross_pay"))),
                            .SSS = If(IsDBNull(reader("sss")), 0.0, Convert.ToDouble(reader("sss"))),
                            .PhilHealth = If(IsDBNull(reader("philhealth")), 0.0, Convert.ToDouble(reader("philhealth"))),
                            .PagIbig = If(IsDBNull(reader("pagibig")), 200.0, Convert.ToDouble(reader("pagibig"))),
                            .WithholdingTax = If(IsDBNull(reader("withholding_tax")), 0.0, Convert.ToDouble(reader("withholding_tax"))),
                            .NetPay = If(IsDBNull(reader("net_pay")), 0.0, Convert.ToDouble(reader("net_pay"))),
                            .Status = If(IsDBNull(reader("status")), "Draft", reader("status").ToString())
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GetPayrollByEmployee(targetEmployeeId As Integer,
                                                Optional periodStart As Date? = Nothing,
                                                Optional periodEnd As Date? = Nothing) As PayrollBreakdown
        If Not CanReadSalaryFor(targetEmployeeId) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked payroll read for employee #{targetEmployeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's payroll data.")
        End If

        Dim pLabel As String = If(periodStart.HasValue, periodStart.Value.ToString("MMM yyyy"), DateTime.UtcNow.ToString("MMM yyyy"))
        LogAuditEvent("VIEW_SALARY", targetEmployeeId, "ALLOWED", $"Viewed payroll breakdown for employee #{targetEmployeeId} ({pLabel})")

        Dim pb As New PayrollBreakdown()
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT e.employeelevel, j.base_salary FROM employees e LEFT JOIN job_position j ON e.jobroleID = j.jobroleID WHERE e.employeeID = @eid LIMIT 1;", conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        pb.BasicSalary = If(IsDBNull(reader("base_salary")), 25000.0, Convert.ToDouble(reader("base_salary")))
                        pb.JobType = If(IsDBNull(reader("employeelevel")), "Fixed", reader("employeelevel").ToString())
                    End If
                End Using
            End Using

            Dim paySql As String = If(periodStart.HasValue AndAlso periodEnd.HasValue,
                "SELECT sss, philhealth, pagibig FROM payroll WHERE employeeID = @eid AND pay_period_start = @ps AND pay_period_end = @pe ORDER BY payID DESC LIMIT 1;",
                "SELECT sss, philhealth, pagibig FROM payroll WHERE employeeID = @eid ORDER BY pay_period_start DESC, payID DESC LIMIT 1;")
            Using cmd As New MySqlCommand(paySql, conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                If periodStart.HasValue AndAlso periodEnd.HasValue Then
                    cmd.Parameters.AddWithValue("@ps", periodStart.Value.ToString("yyyy-MM-dd"))
                    cmd.Parameters.AddWithValue("@pe", periodEnd.Value.ToString("yyyy-MM-dd"))
                End If
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        pb.SSS = If(IsDBNull(reader("sss")), pb.BasicSalary * 0.045, Convert.ToDouble(reader("sss")))
                        pb.PhilHealth = If(IsDBNull(reader("philhealth")), pb.BasicSalary * 0.025, Convert.ToDouble(reader("philhealth")))
                        pb.PagIbig = If(IsDBNull(reader("pagibig")), 200.0, Convert.ToDouble(reader("pagibig")))
                    Else
                        pb.SSS = Math.Round(pb.BasicSalary * 0.045, 2)
                        pb.PhilHealth = Math.Round(pb.BasicSalary * 0.025, 2)
                        pb.PagIbig = 200.0
                    End If
                End Using
            End Using

            Dim attSql As String = If(periodStart.HasValue AndAlso periodEnd.HasValue,
                "SELECT timein, timeout FROM attendance WHERE employeeID = @eid AND timeout IS NOT NULL AND date BETWEEN @ps AND @pe;",
                "SELECT timein, timeout FROM attendance WHERE employeeID = @eid AND timeout IS NOT NULL;")
            Dim totalHrs As Double = 0.0
            Dim otHrs As Double = 0.0
            Dim undertimeHrs As Double = 0.0
            Using cmd As New MySqlCommand(attSql, conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                If periodStart.HasValue AndAlso periodEnd.HasValue Then
                    cmd.Parameters.AddWithValue("@ps", periodStart.Value.ToString("yyyy-MM-dd"))
                    cmd.Parameters.AddWithValue("@pe", periodEnd.Value.ToString("yyyy-MM-dd"))
                End If
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        If Not IsDBNull(reader("timein")) AndAlso Not IsDBNull(reader("timeout")) Then
                            Dim diff As TimeSpan = reader.GetTimeSpan(reader.GetOrdinal("timeout")) - reader.GetTimeSpan(reader.GetOrdinal("timein"))
                            If diff.TotalHours > 0 Then
                                totalHrs += diff.TotalHours
                                If diff.TotalHours > 8.0 Then otHrs += (diff.TotalHours - 8.0) Else If diff.TotalHours < 8.0 Then undertimeHrs += (8.0 - diff.TotalHours)
                            End If
                        End If
                    End While
                End Using
            End Using

            pb.TotalHoursWorked = Math.Round(totalHrs, 1)
            pb.OvertimeHours = Math.Round(otHrs, 1)

            Dim hourlyRate As Double = pb.BasicSalary / (22.0 * 8.0)
            pb.OvertimePay = Math.Round(otHrs * hourlyRate * 1.25, 2)

            Using cmd As New MySqlCommand("SELECT COUNT(*) FROM leave_request WHERE employeeID = @eid AND status = 'Approved' AND leave_type = 'Paid';", conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                pb.PaidLeavePay = Math.Round(Convert.ToInt64(cmd.ExecuteScalar()) * (hourlyRate * 8.0), 2)
            End Using

            pb.ThirteenthMonthPay = Math.Round(pb.BasicSalary / 12.0, 2)
            pb.HolidayPay = Math.Round(hourlyRate * 8.0 * 0.5, 2)
            pb.GrossEarnings = Math.Round(pb.BasicSalary + pb.OvertimePay + pb.PaidLeavePay + pb.HolidayPay, 2)
            pb.AbsenceAndTardiness = Math.Round(undertimeHrs * hourlyRate, 2)
            pb.WithholdingTax = ComputeWithholdingTax(pb.GrossEarnings, pb.SSS, pb.PhilHealth, pb.PagIbig)
            pb.TotalDeductions = Math.Round(pb.SSS + pb.PhilHealth + pb.PagIbig + pb.AbsenceAndTardiness + pb.WithholdingTax, 2)
            pb.NetPay = Math.Round(pb.GrossEarnings - pb.TotalDeductions, 2)
        End Using
        Return pb
    End Function

    Public Shared Function GetPayrollData(employeeId As Integer) As PayrollBreakdown
        Return GetPayrollByEmployee(employeeId)
    End Function

    Public Shared Function GetPayrollAdminList() As List(Of PayrollAdminRow)
        If Not UserSession.HasPermission(Permission.ReadAllPayroll) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked payroll admin directory read without ReadAllPayroll")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to view all employee payroll records.")
        End If

        LogAuditEvent("VIEW_SALARY", Nothing, "ALLOWED", "Viewed HR payroll administration list")

        Dim list As New List(Of PayrollAdminRow)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT e.employeeID, e.jobroleID, e.firstname, e.lastname, d.department_name, j.job_title, j.base_salary, " &
                "COALESCE(p.sss, 0) AS sss, COALESCE(p.philhealth, 0) AS philhealth, COALESCE(p.pagibig, 200) AS pagibig " &
                "FROM employees e " &
                "LEFT JOIN department d ON e.departmentID = d.departmentID " &
                "LEFT JOIN job_position j ON e.jobroleID = j.jobroleID " &
                "LEFT JOIN (SELECT p1.* FROM payroll p1 INNER JOIN (SELECT employeeID, MAX(payID) AS max_id FROM payroll GROUP BY employeeID) p2 ON p1.payID = p2.max_id) p ON e.employeeID = p.employeeID " &
                "ORDER BY e.employeeID ASC;"
            Using cmd As New MySqlCommand(sql, conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New PayrollAdminRow() With {
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .JobRoleID = If(IsDBNull(reader("jobroleID")), 0, Convert.ToInt32(reader("jobroleID"))),
                            .FullName = $"{reader("firstname")} {reader("lastname")}".Trim(),
                            .DepartmentName = If(IsDBNull(reader("department_name")), "General", reader("department_name").ToString()),
                            .JobTitle = If(IsDBNull(reader("job_title")), "Employee", reader("job_title").ToString()),
                            .BaseSalary = If(IsDBNull(reader("base_salary")), 0.0, Convert.ToDouble(reader("base_salary"))),
                            .SSS = If(IsDBNull(reader("sss")), 0.0, Convert.ToDouble(reader("sss"))),
                            .PhilHealth = If(IsDBNull(reader("philhealth")), 0.0, Convert.ToDouble(reader("philhealth"))),
                            .PagIbig = If(IsDBNull(reader("pagibig")), 200.0, Convert.ToDouble(reader("pagibig")))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GeneratePayrollCycle(periodStart As Date, periodEnd As Date) As Integer
        If Not UserSession.HasPermission(Permission.RunPayroll) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked payroll cycle generation without RunPayroll")
            Throw New UnauthorizedAccessException("Access denied: Running payroll cycles requires RunPayroll permission.")
        End If

        Dim count As Integer = 0
        Using conn = GetConnection()
            conn.Open()
            Dim empIds As New List(Of (EmpId As Integer, JobRoleId As Integer, BaseSal As Double))()
            Using cmd As New MySqlCommand("SELECT e.employeeID, e.jobroleID, j.base_salary FROM employees e JOIN job_position j ON e.jobroleID = j.jobroleID WHERE e.status <> 'retired';", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        empIds.Add((Convert.ToInt32(reader("employeeID")), Convert.ToInt32(reader("jobroleID")), Convert.ToDouble(reader("base_salary"))))
                    End While
                End Using
            End Using

            For Each emp In empIds
                Dim otHrs As Double = 0.0, utHrs As Double = 0.0
                Using attCmd As New MySqlCommand("SELECT timein, timeout FROM attendance WHERE employeeID = @eid AND timeout IS NOT NULL AND date BETWEEN @ps AND @pe;", conn)
                    attCmd.Parameters.AddWithValue("@eid", emp.EmpId)
                    attCmd.Parameters.AddWithValue("@ps", periodStart.ToString("yyyy-MM-dd"))
                    attCmd.Parameters.AddWithValue("@pe", periodEnd.ToString("yyyy-MM-dd"))
                    Using reader = attCmd.ExecuteReader()
                        While reader.Read()
                            Dim diff = reader.GetTimeSpan(reader.GetOrdinal("timeout")) - reader.GetTimeSpan(reader.GetOrdinal("timein"))
                            If diff.TotalHours > 8.0 Then otHrs += diff.TotalHours - 8.0 Else If diff.TotalHours > 0 AndAlso diff.TotalHours < 8.0 Then utHrs += 8.0 - diff.TotalHours
                        End While
                    End Using
                End Using

                Dim unpaidDays As Long = 0
                Using lvCmd As New MySqlCommand("SELECT COUNT(*) FROM leave_request WHERE employeeID = @eid AND status = 'Approved' AND leave_type = 'Unpaid' AND date_from <= @pe AND date_to >= @ps;", conn)
                    lvCmd.Parameters.AddWithValue("@eid", emp.EmpId)
                    lvCmd.Parameters.AddWithValue("@ps", periodStart.ToString("yyyy-MM-dd"))
                    lvCmd.Parameters.AddWithValue("@pe", periodEnd.ToString("yyyy-MM-dd"))
                    unpaidDays = Convert.ToInt64(lvCmd.ExecuteScalar())
                End Using

                Dim hourlyRate As Double = emp.BaseSal / (22.0 * 8.0)
                Dim otPay As Double = Math.Round(otHrs * hourlyRate * 1.25, 2)
                Dim utDed As Double = Math.Round((utHrs + (unpaidDays * 8.0)) * hourlyRate, 2)
                Dim gross As Double = Math.Round(Math.Max(0.0, emp.BaseSal + otPay - utDed), 2)
                Dim sss As Double = Math.Round(emp.BaseSal * 0.045, 2)
                Dim ph As Double = Math.Round(emp.BaseSal * 0.025, 2)
                Dim pi As Double = 200.0
                Dim tax As Double = ComputeWithholdingTax(gross, sss, ph, pi)
                Dim net As Double = Math.Round(gross - (sss + ph + pi + tax), 2)

                Dim existingId As Object = Nothing
                Using chk As New MySqlCommand("SELECT payID FROM payroll WHERE employeeID = @eid AND pay_period_start = @ps AND pay_period_end = @pe LIMIT 1;", conn)
                    chk.Parameters.AddWithValue("@eid", emp.EmpId)
                    chk.Parameters.AddWithValue("@ps", periodStart.ToString("yyyy-MM-dd"))
                    chk.Parameters.AddWithValue("@pe", periodEnd.ToString("yyyy-MM-dd"))
                    existingId = chk.ExecuteScalar()
                End Using

                If existingId IsNot Nothing AndAlso Not IsDBNull(existingId) Then
                    Using upd As New MySqlCommand("UPDATE payroll SET sss=@sss, philhealth=@ph, pagibig=@pi, overtime_hours=@ot, undertime_hours=@ut, gross_pay=@g, withholding_tax=@t, net_pay=@n WHERE payID=@pid AND status='Draft';", conn)
                        upd.Parameters.AddWithValue("@sss", sss) : upd.Parameters.AddWithValue("@ph", ph) : upd.Parameters.AddWithValue("@pi", pi)
                        upd.Parameters.AddWithValue("@ot", Math.Round(otHrs, 2)) : upd.Parameters.AddWithValue("@ut", Math.Round(utHrs, 2))
                        upd.Parameters.AddWithValue("@g", gross) : upd.Parameters.AddWithValue("@t", tax) : upd.Parameters.AddWithValue("@n", net)
                        upd.Parameters.AddWithValue("@pid", existingId)
                        count += upd.ExecuteNonQuery()
                    End Using
                Else
                    Using ins As New MySqlCommand("INSERT INTO payroll (employeeID, jobroleID, pay_period_start, pay_period_end, sss, philhealth, pagibig, overtime_hours, undertime_hours, gross_pay, withholding_tax, net_pay, status) VALUES (@eid, @jid, @ps, @pe, @sss, @ph, @pi, @ot, @ut, @g, @t, @n, 'Draft');", conn)
                        ins.Parameters.AddWithValue("@eid", emp.EmpId) : ins.Parameters.AddWithValue("@jid", emp.JobRoleId)
                        ins.Parameters.AddWithValue("@ps", periodStart.ToString("yyyy-MM-dd")) : ins.Parameters.AddWithValue("@pe", periodEnd.ToString("yyyy-MM-dd"))
                        ins.Parameters.AddWithValue("@sss", sss) : ins.Parameters.AddWithValue("@ph", ph) : ins.Parameters.AddWithValue("@pi", pi)
                        ins.Parameters.AddWithValue("@ot", Math.Round(otHrs, 2)) : ins.Parameters.AddWithValue("@ut", Math.Round(utHrs, 2))
                        ins.Parameters.AddWithValue("@g", gross) : ins.Parameters.AddWithValue("@t", tax) : ins.Parameters.AddWithValue("@n", net)
                        count += ins.ExecuteNonQuery()
                    End Using
                End If
            Next
        End Using

        LogAuditEvent("RUN_PAYROLL", Nothing, "ALLOWED", $"Generated draft payroll cycle {periodStart:yyyy-MM-dd} to {periodEnd:yyyy-MM-dd} ({count} records)")
        Return count
    End Function

    Public Shared Function FinalizePayrollPeriod(periodStart As Date, periodEnd As Date) As Integer
        If Not UserSession.HasPermission(Permission.RunPayroll) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked payroll finalization without RunPayroll")
            Throw New UnauthorizedAccessException("Access denied: Finalizing payroll requires RunPayroll permission.")
        End If

        Dim affectedEmpIds As New List(Of Integer)()
        Dim updated As Integer = 0
        Using conn = GetConnection()
            conn.Open()
            Using sel As New MySqlCommand("SELECT DISTINCT employeeID FROM payroll WHERE pay_period_start = @ps AND pay_period_end = @pe AND status = 'Draft';", conn)
                sel.Parameters.AddWithValue("@ps", periodStart.ToString("yyyy-MM-dd"))
                sel.Parameters.AddWithValue("@pe", periodEnd.ToString("yyyy-MM-dd"))
                Using reader = sel.ExecuteReader()
                    While reader.Read()
                        affectedEmpIds.Add(Convert.ToInt32(reader("employeeID")))
                    End While
                End Using
            End Using

            Using upd As New MySqlCommand("UPDATE payroll SET status = 'Finalized' WHERE pay_period_start = @ps AND pay_period_end = @pe AND status = 'Draft';", conn)
                upd.Parameters.AddWithValue("@ps", periodStart.ToString("yyyy-MM-dd"))
                upd.Parameters.AddWithValue("@pe", periodEnd.ToString("yyyy-MM-dd"))
                updated = upd.ExecuteNonQuery()
            End Using
        End Using

        For Each eid In affectedEmpIds
            AddNotification(eid, $"Your payslip for {periodStart:MMM dd} - {periodEnd:MMM dd, yyyy} has been finalized.")
        Next

        LogAuditEvent("FINALIZE_PAYROLL", Nothing, "ALLOWED", $"Finalized payroll cycle {periodStart:yyyy-MM-dd} to {periodEnd:yyyy-MM-dd} ({updated} records)")
        Return updated
    End Function

    Public Shared Function UpdateEmployeePayroll(targetEmployeeId As Integer,
                                                 jobRoleId As Integer,
                                                 baseSalary As Double,
                                                 sss As Double,
                                                 philHealth As Double,
                                                 pagIbig As Double) As Boolean
        If Not UserSession.HasPermission(Permission.ManageSalaries) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked payroll update attempt for employee #{targetEmployeeId}")
            Throw New UnauthorizedAccessException("Access denied: Updating salaries requires ManageSalaries permission.")
        End If
        If baseSalary < 0 OrElse sss < 0 OrElse philHealth < 0 OrElse pagIbig < 0 Then
            Throw New ArgumentOutOfRangeException("Payroll values cannot be negative.")
        End If

        Dim tax As Double = ComputeWithholdingTax(baseSalary, sss, philHealth, pagIbig)
        Dim net As Double = Math.Round(baseSalary - (sss + philHealth + pagIbig + tax), 2)

        Using conn = GetConnection()
            conn.Open()

            Dim payIdObj As Object = Nothing
            Using checkCmd As New MySqlCommand("SELECT payID FROM payroll WHERE employeeID = @eid ORDER BY pay_period_start DESC, payID DESC LIMIT 1;", conn)
                checkCmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                payIdObj = checkCmd.ExecuteScalar()
            End Using

            If payIdObj IsNot Nothing AndAlso Not IsDBNull(payIdObj) Then
                Using updCmd As New MySqlCommand("UPDATE payroll SET sss=@sss, philhealth=@ph, pagibig=@pi, gross_pay=@g, withholding_tax=@t, net_pay=@n WHERE payID=@pid;", conn)
                    updCmd.Parameters.AddWithValue("@sss", sss) : updCmd.Parameters.AddWithValue("@ph", philHealth) : updCmd.Parameters.AddWithValue("@pi", pagIbig)
                    updCmd.Parameters.AddWithValue("@g", baseSalary) : updCmd.Parameters.AddWithValue("@t", tax) : updCmd.Parameters.AddWithValue("@n", net)
                    updCmd.Parameters.AddWithValue("@pid", payIdObj)
                    updCmd.ExecuteNonQuery()
                End Using
            Else
                Dim pStart As New Date(DateTime.Today.Year, DateTime.Today.Month, 1)
                Dim pEnd As Date = pStart.AddMonths(1).AddDays(-1)
                Using insCmd As New MySqlCommand("INSERT INTO payroll (employeeID, jobroleID, pay_period_start, pay_period_end, sss, philhealth, pagibig, gross_pay, withholding_tax, net_pay, status) VALUES (@eid, @jid, @ps, @pe, @sss, @ph, @pi, @g, @t, @n, 'Draft');", conn)
                    insCmd.Parameters.AddWithValue("@eid", targetEmployeeId) : insCmd.Parameters.AddWithValue("@jid", jobRoleId)
                    insCmd.Parameters.AddWithValue("@ps", pStart.ToString("yyyy-MM-dd")) : insCmd.Parameters.AddWithValue("@pe", pEnd.ToString("yyyy-MM-dd"))
                    insCmd.Parameters.AddWithValue("@sss", sss) : insCmd.Parameters.AddWithValue("@ph", philHealth) : insCmd.Parameters.AddWithValue("@pi", pagIbig)
                    insCmd.Parameters.AddWithValue("@g", baseSalary) : insCmd.Parameters.AddWithValue("@t", tax) : insCmd.Parameters.AddWithValue("@n", net)
                    insCmd.ExecuteNonQuery()
                End Using
            End If
        End Using

        AddNotification(targetEmployeeId, "Your payroll record has been updated by HR & Payroll.")
        LogAuditEvent("UPDATE_SALARY", targetEmployeeId, "ALLOWED", $"Updated payroll record and statutory deductions for employee #{targetEmployeeId}")
        Return True
    End Function

    Public Shared Function UpdateJobBaseSalary(jobRoleId As Integer, newBaseSalary As Double, Optional targetEmployeeId As Integer? = Nothing) As Boolean
        If Not UserSession.HasPermission(Permission.ManageSalaries) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked salary update attempt for job role #{jobRoleId}")
            Throw New UnauthorizedAccessException("Access denied: Updating salaries requires ManageSalaries permission.")
        End If
        If newBaseSalary < 0 Then Throw New ArgumentOutOfRangeException(NameOf(newBaseSalary), "Base salary cannot be negative.")

        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE job_position SET base_salary = @sal WHERE jobroleID = @jid;", conn)
                cmd.Parameters.AddWithValue("@sal", newBaseSalary)
                cmd.Parameters.AddWithValue("@jid", jobRoleId)
                Dim updated As Boolean = cmd.ExecuteNonQuery() > 0
                If updated Then LogAuditEvent("UPDATE_SALARY", targetEmployeeId, "ALLOWED", $"Updated base salary for job role #{jobRoleId}")
                Return updated
            End Using
        End Using
    End Function

    Public Shared Function GetNotifications(employeeId As Integer) As List(Of NotificationItem)
        If employeeId <> UserSession.CurrentUserId Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked notification read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You can only view your own notifications.")
        End If

        CleanOldNotifications()
        Dim list As New List(Of NotificationItem)()
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT notifID, employeeID, message, is_read, created_at FROM notification WHERE employeeID = @eid ORDER BY created_at DESC, notifID DESC;", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        list.Add(New NotificationItem() With {
                            .NotifID = Convert.ToInt32(reader("notifID")),
                            .EmployeeID = Convert.ToInt32(reader("employeeID")),
                            .Message = If(IsDBNull(reader("message")), "", reader("message").ToString()),
                            .IsRead = If(IsDBNull(reader("is_read")), False, Convert.ToInt32(reader("is_read")) <> 0),
                            .CreatedAt = If(IsDBNull(reader("created_at")), DateTime.Now, Convert.ToDateTime(reader("created_at")))
                        })
                    End While
                End Using
            End Using
        End Using
        Return list
    End Function

    Public Shared Function GetUnreadNotificationCount(employeeId As Integer) As Integer
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("SELECT COUNT(*) FROM notification WHERE employeeID = @eid AND is_read = 0;", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Return Convert.ToInt32(cmd.ExecuteScalar())
            End Using
        End Using
    End Function

    Public Shared Function MarkNotificationAsRead(notifId As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE notification SET is_read = 1 WHERE notifID = @nid AND employeeID = @eid;", conn)
                cmd.Parameters.AddWithValue("@nid", notifId)
                cmd.Parameters.AddWithValue("@eid", UserSession.CurrentUserId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Function MarkAllNotificationsAsRead(employeeId As Integer) As Boolean
        If employeeId <> UserSession.CurrentUserId Then
            LogAuditEvent("DENIED_ACCESS", employeeId, "DENIED", $"Blocked mark-all-read for employee #{employeeId}")
            Throw New UnauthorizedAccessException("Access denied: You can only update your own notifications.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("UPDATE notification SET is_read = 1 WHERE employeeID = @eid;", conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Function DeleteNotification(notifId As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Using cmd As New MySqlCommand("DELETE FROM notification WHERE notifID = @nid AND employeeID = @eid;", conn)
                cmd.Parameters.AddWithValue("@nid", notifId)
                cmd.Parameters.AddWithValue("@eid", UserSession.CurrentUserId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Sub AddNotification(employeeId As Integer, message As String)
        Try
            Using conn = GetConnection()
                conn.Open()
                Using cmd As New MySqlCommand("INSERT INTO notification (employeeID, message, is_read, created_at) VALUES (@eid, @msg, 0, NOW());", conn)
                    cmd.Parameters.AddWithValue("@eid", employeeId)
                    cmd.Parameters.AddWithValue("@msg", message)
                    cmd.ExecuteNonQuery()
                End Using
            End Using
        Catch ex As Exception
        End Try
    End Sub

    Public Shared Sub CleanOldNotifications()
        Try
            Using conn = GetConnection()
                conn.Open()
                Using cmd As New MySqlCommand("DELETE FROM notification WHERE created_at < DATE_SUB(NOW(), INTERVAL 30 DAY);", conn)
                    cmd.ExecuteNonQuery()
                End Using
            End Using
        Catch ex As Exception
        End Try
    End Sub
End Class
