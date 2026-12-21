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
        If cleaned.Length > 500 Then
            cleaned = cleaned.Substring(0, 500)
        End If
        Return cleaned
    End Function

    Private Shared Function CanReadSalaryFor(targetEmployeeId As Integer) As Boolean
        If Not UserSession.IsLoggedIn Then Return False
        Dim canReadOwn As Boolean = (targetEmployeeId = UserSession.CurrentUserId AndAlso UserSession.HasPermission(Permission.ReadOwnPayroll))
        Dim canReadAll As Boolean = UserSession.HasPermission(Permission.ReadAllPayroll)
        Return canReadOwn OrElse canReadAll
    End Function

    Public Shared Function GetConnection() As MySqlConnection
        Return New MySqlConnection(ConnectionString)
    End Function

    ''' <summary>
    ''' Ensures the append-only audit_logs table exists.
    ''' </summary>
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
            ' Avoid exposing connection details in exceptions
        End Try
    End Sub

    ''' <summary>
    ''' Append-only audit log writer. Never store raw salary amounts, passwords, or connection strings in details.
    ''' No UPDATE or DELETE methods are exposed for audit_logs.
    ''' </summary>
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
            ' Fail silently on audit write error to avoid leaking internal DB/credential details
        End Try
    End Sub

    ''' <summary>
    ''' Reads audit log entries (read-only DTOs) with optional outcome filter (ALL, ALLOWED, DENIED).
    ''' Requires Permission.ReadAuditLogs.
    ''' </summary>
    Public Shared Function GetAuditLogs(Optional limit As Integer = 100, Optional outcomeFilter As String = "ALL") As List(Of AuditLogEntry)
        If Not UserSession.HasPermission(Permission.ReadAuditLogs) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Attempted to read audit logs without ReadAuditLogs permission")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to read audit logs.")
        End If

        Dim safeLimit As Integer = Math.Max(1, Math.Min(limit, 500))
        Dim filter As String = If(outcomeFilter, "ALL").Trim().ToUpperInvariant()
        Dim useFilter As Boolean = (filter = "ALLOWED" OrElse filter = "DENIED")
        Dim list As New List(Of AuditLogEntry)()

        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT log_id, timestamp_utc, actor_user_id, actor_role, action_type, target_user_id, outcome, details " &
                "FROM audit_logs " &
                If(useFilter, "WHERE outcome = @outcome ", "") &
                "ORDER BY log_id DESC LIMIT @lim;"
            Using cmd As New MySqlCommand(sql, conn)
                If useFilter Then
                    cmd.Parameters.AddWithValue("@outcome", filter)
                End If
                cmd.Parameters.AddWithValue("@lim", safeLimit)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim targetId As Integer? = Nothing
                        If Not IsDBNull(reader("target_user_id")) Then
                            targetId = Convert.ToInt32(reader("target_user_id"))
                        End If

                        Dim entry As New AuditLogEntry(
                            logId:=Convert.ToInt32(reader("log_id")),
                            timestampUtc:=reader("timestamp_utc").ToString(),
                            actorUserId:=Convert.ToInt32(reader("actor_user_id")),
                            actorRole:=UserSession.ParseRole(reader("actor_role").ToString()),
                            actionType:=reader("action_type").ToString(),
                            targetUserId:=targetId,
                            outcome:=reader("outcome").ToString(),
                            details:=If(IsDBNull(reader("details")), "", reader("details").ToString())
                        )
                        list.Add(entry)
                    End While
                End Using
            End Using
        End Using

        Return list
    End Function

    ''' <summary>
    ''' Returns all user accounts and roles for IT Admin management. Zero salary columns selected.
    ''' </summary>
    Public Shared Function GetAllUserRoles() As List(Of UserRoleRecord)
        If Not UserSession.HasPermission(Permission.ManageUsers) AndAlso Not UserSession.HasPermission(Permission.AssignRoles) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked user role directory read without ManageUsers/AssignRoles")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to view user role assignments.")
        End If

        Dim list As New List(Of UserRoleRecord)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT e.employeeID, a.username, e.firstname, e.lastname, d.department_name, j.job_title, a.role " &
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

    Public Shared Function AuthenticateUser(username As String, password As String) As Employee
        Dim emp As Employee = Nothing

        Using conn = GetConnection()
            conn.Open()
            ' Omit base_salary from authentication SELECT so unauthorized roles (Manager, ItAdmin) never load salary into memory.
            Dim sql As String = "SELECT a.accountID, a.employeeID, a.username, a.password, a.role, " &
                                "e.firstname, e.lastname, e.email, e.contact, e.status, e.employeelevel, " &
                                "d.departmentID, d.department_name, " &
                                "j.jobroleID, j.job_title " &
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
                        Dim accountId As Integer = Convert.ToInt32(reader("accountID"))
                        Dim passwordMatched As Boolean = False
                        Dim needsHashUpgrade As Boolean = False

                        If dbPassword.StartsWith("$2") Then
                            ' BCrypt hash match
                            Try
                                passwordMatched = BCrypt.Net.BCrypt.Verify(password, dbPassword)
                            Catch ex As Exception
                                passwordMatched = False
                            End Try
                        ElseIf String.Equals(password, dbPassword, StringComparison.Ordinal) Then
                            ' Legacy plaintext seed match -> upgrade to salted BCrypt hash after reader closes
                            passwordMatched = True
                            needsHashUpgrade = True
                        End If

                        If passwordMatched Then
                            Dim parsedRole As UserRole = UserSession.ParseRole(If(IsDBNull(reader("role")), "employee", reader("role").ToString()))
                            emp = New Employee() With {
                                .EmployeeID = Convert.ToInt32(reader("employeeID")),
                                .DepartmentID = If(IsDBNull(reader("departmentID")), 0, Convert.ToInt32(reader("departmentID"))),
                                .DepartmentName = If(IsDBNull(reader("department_name")), "General", reader("department_name").ToString()),
                                .JobRoleID = If(IsDBNull(reader("jobroleID")), 0, Convert.ToInt32(reader("jobroleID"))),
                                .JobTitle = If(IsDBNull(reader("job_title")), "Employee", reader("job_title").ToString()),
                                .Role = parsedRole,
                                .FirstName = If(IsDBNull(reader("firstname")), "", reader("firstname").ToString()),
                                .LastName = If(IsDBNull(reader("lastname")), "", reader("lastname").ToString()),
                                .Email = If(IsDBNull(reader("email")), "", reader("email").ToString()),
                                .Contact = If(IsDBNull(reader("contact")), "", reader("contact").ToString()),
                                .Status = If(IsDBNull(reader("status")), "active", reader("status").ToString()),
                                .EmployeeLevel = If(IsDBNull(reader("employeelevel")), "Fixed", reader("employeelevel").ToString()),
                                .BaseSalary = 0.0
                            }
                        End If
                    End If
                End Using
            End Using

            ' Upgrade plaintext seed password to salted BCrypt hash on first successful login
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
                        Dim updSql As String = "UPDATE account SET password = @hp WHERE employeeID = @eid;"
                        Using updCmd As New MySqlCommand(updSql, conn)
                            updCmd.Parameters.AddWithValue("@hp", newHash)
                            updCmd.Parameters.AddWithValue("@eid", emp.EmployeeID)
                            updCmd.ExecuteNonQuery()
                        End Using
                    End If
                Catch ex As Exception
                    ' Never leak password or DB details
                End Try
            End If

            ' Load base_salary ONLY for roles allowed to view payroll data (Employee own, HrPayroll).
            If emp IsNot Nothing AndAlso (emp.Role = UserRole.Employee OrElse emp.Role = UserRole.HrPayroll) AndAlso emp.JobRoleID > 0 Then
                Dim salSql As String = "SELECT base_salary FROM job_position WHERE jobroleID = @jid LIMIT 1;"
                Using salCmd As New MySqlCommand(salSql, conn)
                    salCmd.Parameters.AddWithValue("@jid", emp.JobRoleID)
                    Dim salObj As Object = salCmd.ExecuteScalar()
                    If salObj IsNot Nothing AndAlso Not IsDBNull(salObj) Then
                        emp.BaseSalary = Convert.ToDouble(salObj)
                    End If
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

    Public Shared Function SubmitAccountRequest(firstname As String, lastname As String, email As String, contact As String, username As String, password As String) As Boolean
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
                cmd.Parameters.AddWithValue("@pw", password.Trim())
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Function GetEmployeeProfile(employeeId As Integer) As Employee
        Dim includeSalary As Boolean = CanReadSalaryFor(employeeId)

        Using conn = GetConnection()
            conn.Open()
            ' Data masking fallback: omit base_salary from SQL SELECT when caller lacks salary access.
            Dim salaryColumn As String = If(includeSalary, ", j.base_salary", "")
            Dim sql As String = "SELECT e.employeeID, e.firstname, e.lastname, e.email, e.contact, e.status, e.employeelevel, " &
                                "d.departmentID, d.department_name, " &
                                "j.jobroleID, j.job_title" & salaryColumn & ", " &
                                "a.role " &
                                "FROM employees e " &
                                "LEFT JOIN department d ON e.departmentID = d.departmentID " &
                                "LEFT JOIN job_position j ON e.jobroleID = j.jobroleID " &
                                "LEFT JOIN account a ON e.employeeID = a.employeeID " &
                                "WHERE e.employeeID = @eid LIMIT 1;"

            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        Dim emp As New Employee() With {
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
                        Return emp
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
            Dim sql As String = "UPDATE employees SET firstname = @fn, lastname = @ln, email = @em, contact = @ct WHERE employeeID = @eid;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@fn", firstName.Trim())
                cmd.Parameters.AddWithValue("@ln", lastName.Trim())
                cmd.Parameters.AddWithValue("@em", email.Trim())
                cmd.Parameters.AddWithValue("@ct", contact.Trim())
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    ''' <summary>
    ''' Updates a user's RBAC role. Requires Permission.AssignRoles.
    ''' </summary>
    Public Shared Function UpdateUserRole(targetUserId As Integer, newRole As UserRole) As Boolean
        If Not UserSession.HasPermission(Permission.AssignRoles) Then
            LogAuditEvent("DENIED_ACCESS", targetUserId, "DENIED", $"Blocked role update attempt for employee #{targetUserId}")
            Throw New UnauthorizedAccessException("Access denied: Assigning roles requires AssignRoles permission.")
        End If

        Dim roleStr As String = UserSession.ToDbRoleString(newRole)
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "UPDATE account SET role = @role WHERE employeeID = @eid;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@role", roleStr)
                cmd.Parameters.AddWithValue("@eid", targetUserId)
                Dim updated As Boolean = cmd.ExecuteNonQuery() > 0
                If updated Then
                    LogAuditEvent("UPDATE_ROLE", targetUserId, "ALLOWED", $"Updated role for employee #{targetUserId} to {roleStr}")
                End If
                Return updated
            End Using
        End Using
    End Function

    Public Shared Function GetPerformance(employeeId As Integer) As (Rating As Integer, Review As String)
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT performance_rating, performance_review FROM performance WHERE employeeID = @eid ORDER BY performanceID DESC LIMIT 1;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        Dim r As Integer = If(IsDBNull(reader("performance_rating")), 5, Convert.ToInt32(reader("performance_rating")))
                        Dim rev As String = If(IsDBNull(reader("performance_review")), "Good progress", reader("performance_review").ToString())
                        Return (r, rev)
                    End If
                End Using
            End Using
        End Using
        Return (5, "Consistent performance and reliable collaboration.")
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
                        If Not IsDBNull(reader("timein")) Then
                            item.TimeIn = reader.GetTimeSpan(reader.GetOrdinal("timein"))
                        End If
                        If Not IsDBNull(reader("timeout")) Then
                            item.TimeOut = reader.GetTimeSpan(reader.GetOrdinal("timeout"))
                        End If
                        Return item
                    End If
                End Using
            End Using
        End Using
        Return Nothing
    End Function

    Public Shared Function ClockIn(employeeId As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim checkSql As String = "SELECT COUNT(*) FROM attendance WHERE employeeID = @eid AND date = CURDATE();"
            Using checkCmd As New MySqlCommand(checkSql, conn)
                checkCmd.Parameters.AddWithValue("@eid", employeeId)
                Dim count As Long = Convert.ToInt64(checkCmd.ExecuteScalar())
                If count > 0 Then
                    Return False ' Already clocked in today
                End If
            End Using

            Dim sql As String = "INSERT INTO attendance (employeeID, date, timein, timeout) VALUES (@eid, CURDATE(), CURTIME(), NULL);"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Dim res As Boolean = cmd.ExecuteNonQuery() > 0
                If res Then
                    AddNotification(employeeId, $"You clocked in today at {DateTime.Now:hh:mm tt}.")
                End If
                Return res
            End Using
        End Using
    End Function

    Public Shared Function ClockOut(employeeId As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "UPDATE attendance SET timeout = CURTIME() WHERE employeeID = @eid AND date = CURDATE() AND (timeout IS NULL OR timeout = '00:00:00') ORDER BY attendanceID DESC LIMIT 1;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Dim res As Boolean = cmd.ExecuteNonQuery() > 0
                If res Then
                    AddNotification(employeeId, $"You clocked out today at {DateTime.Now:hh:mm tt}.")
                End If
                Return res
            End Using
        End Using
    End Function

    Public Shared Function GetAttendanceRecords(employeeId As Integer) As List(Of AttendanceItem)
        Dim list As New List(Of AttendanceItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT a.attendanceID, a.employeeID, a.date, a.timein, a.timeout, " &
                                "COALESCE(s.no_of_hours, 8) as schedHours " &
                                "FROM attendance a " &
                                "LEFT JOIN schedule s ON a.employeeID = s.employeeID AND a.date = s.date " &
                                "WHERE a.employeeID = @eid " &
                                "ORDER BY a.date DESC, a.attendanceID DESC LIMIT 30;"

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
                        If Not IsDBNull(reader("timein")) Then
                            item.TimeIn = reader.GetTimeSpan(reader.GetOrdinal("timein"))
                        End If
                        If Not IsDBNull(reader("timeout")) Then
                            item.TimeOut = reader.GetTimeSpan(reader.GetOrdinal("timeout"))
                        End If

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

    Public Shared Function GetUpcomingSchedules(employeeId As Integer) As List(Of ScheduleItem)
        Dim list As New List(Of ScheduleItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT scheduleID, employeeID, date, time, no_of_hours FROM schedule WHERE employeeID = @eid ORDER BY date DESC LIMIT 15;"
            Using cmd As New MySqlCommand(sql, conn)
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

    ''' <summary>
    ''' Returns employees in a department for Manager roster. Zero salary columns selected.
    ''' Requires Permission.ReadTeamSchedules AND same department scope.
    ''' </summary>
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
                "FROM employees e " &
                "LEFT JOIN job_position j ON e.jobroleID = j.jobroleID " &
                "WHERE e.departmentID = @did " &
                "ORDER BY e.employeeID ASC;"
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

    ''' <summary>
    ''' Returns leave requests for a department. Requires Permission.ApproveLeaveRequests AND same department scope.
    ''' </summary>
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
                "FROM leave_request l " &
                "JOIN employees e ON l.employeeID = e.employeeID " &
                "WHERE e.departmentID = @did " &
                "ORDER BY l.created_at DESC;"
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

    ''' <summary>
    ''' Approves or rejects a leave request within the manager's department.
    ''' </summary>
    Public Shared Function DecideLeaveRequest(leaveId As Integer, approve As Boolean) As Boolean
        If Not UserSession.HasPermission(Permission.ApproveLeaveRequests) Then
            LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", $"Blocked leave decision #{leaveId} without ApproveLeaveRequests")
            Throw New UnauthorizedAccessException("Access denied: You do not have permission to approve leave requests.")
        End If

        Dim targetEmpId As Integer = 0
        Dim targetDeptId As Integer = 0
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String =
                "SELECT l.employeeID, e.departmentID FROM leave_request l " &
                "JOIN employees e ON l.employeeID = e.employeeID " &
                "WHERE l.leaveID = @lid LIMIT 1;"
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
            Dim updSql As String = "UPDATE leave_request SET status = @st, decided_at = NOW() WHERE leaveID = @lid;"
            Using updCmd As New MySqlCommand(updSql, conn)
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

    ''' <summary>
    ''' Reads payroll admin rows for HR/Payroll Officer. Requires Permission.ReadAllPayroll.
    ''' Logs VIEW_SALARY without raw amounts.
    ''' </summary>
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
                "LEFT JOIN payroll p ON e.employeeID = p.employeeID " &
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

    ''' <summary>
    ''' Updates an employee's job base salary and statutory deductions. Requires Permission.ManageSalaries.
    ''' Never records raw salary values in audit_logs.
    ''' </summary>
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

        Using conn = GetConnection()
            conn.Open()
            Dim salSql As String = "UPDATE job_position SET base_salary = @sal WHERE jobroleID = @jid;"
            Using cmd As New MySqlCommand(salSql, conn)
                cmd.Parameters.AddWithValue("@sal", baseSalary)
                cmd.Parameters.AddWithValue("@jid", jobRoleId)
                cmd.ExecuteNonQuery()
            End Using

            Dim checkSql As String = "SELECT payID FROM payroll WHERE employeeID = @eid LIMIT 1;"
            Dim payIdObj As Object = Nothing
            Using checkCmd As New MySqlCommand(checkSql, conn)
                checkCmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                payIdObj = checkCmd.ExecuteScalar()
            End Using

            If payIdObj IsNot Nothing AndAlso Not IsDBNull(payIdObj) Then
                Dim updSql As String = "UPDATE payroll SET sss = @sss, philhealth = @ph, pagibig = @pi WHERE payID = @pid;"
                Using updCmd As New MySqlCommand(updSql, conn)
                    updCmd.Parameters.AddWithValue("@sss", sss)
                    updCmd.Parameters.AddWithValue("@ph", philHealth)
                    updCmd.Parameters.AddWithValue("@pi", pagIbig)
                    updCmd.Parameters.AddWithValue("@pid", payIdObj)
                    updCmd.ExecuteNonQuery()
                End Using
            Else
                Dim insSql As String = "INSERT INTO payroll (employeeID, jobroleID, sss, philhealth, pagibig) VALUES (@eid, @jid, @sss, @ph, @pi);"
                Using insCmd As New MySqlCommand(insSql, conn)
                    insCmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                    insCmd.Parameters.AddWithValue("@jid", jobRoleId)
                    insCmd.Parameters.AddWithValue("@sss", sss)
                    insCmd.Parameters.AddWithValue("@ph", philHealth)
                    insCmd.Parameters.AddWithValue("@pi", pagIbig)
                    insCmd.ExecuteNonQuery()
                End Using
            End If
        End Using

        LogAuditEvent("UPDATE_SALARY", targetEmployeeId, "ALLOWED", $"Updated base salary and statutory deductions for employee #{targetEmployeeId}")
        Return True
    End Function

    ''' <summary>
    ''' Reads schedules for a department. Requires Permission.ReadTeamSchedules AND same department scope.
    ''' </summary>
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
                "FROM schedule s " &
                "JOIN employees e ON s.employeeID = e.employeeID " &
                "WHERE e.departmentID = @did " &
                "ORDER BY s.date DESC LIMIT 50;"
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

    ''' <summary>
    ''' Assigns or updates a shift for an employee within the manager's own department.
    ''' Requires Permission.AssignTeamShifts AND same department scope.
    ''' </summary>
    Public Shared Function AssignShift(targetEmployeeId As Integer, schedDate As Date, schedTime As TimeSpan, hours As Integer) As Boolean
        If Not UserSession.HasPermission(Permission.AssignTeamShifts) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked shift assignment without AssignTeamShifts for employee #{targetEmployeeId}")
            Throw New UnauthorizedAccessException("Access denied: Assigning shifts requires AssignTeamShifts permission.")
        End If

        Dim targetDeptId As Integer = 0
        Using conn = GetConnection()
            conn.Open()
            Dim deptSql As String = "SELECT departmentID FROM employees WHERE employeeID = @eid LIMIT 1;"
            Using deptCmd As New MySqlCommand(deptSql, conn)
                deptCmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                Dim deptObj As Object = deptCmd.ExecuteScalar()
                If deptObj IsNot Nothing AndAlso Not IsDBNull(deptObj) Then
                    targetDeptId = Convert.ToInt32(deptObj)
                End If
            End Using
        End Using

        If Not UserSession.IsSameDepartment(targetDeptId) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked cross-department shift assignment for employee #{targetEmployeeId} (dept #{targetDeptId})")
            Throw New UnauthorizedAccessException("Access denied: Managers can only assign shifts within their own department.")
        End If

        Dim success As Boolean = UpsertScheduleRecord(targetEmployeeId, schedDate, schedTime, hours)
        If success Then
            LogAuditEvent("ASSIGN_SHIFT", targetEmployeeId, "ALLOWED", $"Assigned {hours}-hour shift on {schedDate:yyyy-MM-dd} for employee #{targetEmployeeId}")
        End If
        Return success
    End Function

    Public Shared Function GetAvailableScheduleTemplates() As List(Of ScheduleTemplateItem)
        Dim list As New List(Of ScheduleTemplateItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT templateID, label, start_time, no_of_hours FROM schedule_template ORDER BY templateID;"
            Using cmd As New MySqlCommand(sql, conn)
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

    Public Shared Function RegisterSchedule(employeeId As Integer, schedDate As Date, schedTime As TimeSpan, hours As Integer) As Boolean
        If employeeId <> UserSession.CurrentUserId Then
            Return AssignShift(employeeId, schedDate, schedTime, hours)
        End If
        Return UpsertScheduleRecord(employeeId, schedDate, schedTime, hours)
    End Function

    Private Shared Function UpsertScheduleRecord(employeeId As Integer, schedDate As Date, schedTime As TimeSpan, hours As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim checkSql As String = "SELECT scheduleID FROM schedule WHERE employeeID = @eid AND date = @dt LIMIT 1;"
            Dim existingId As Object = Nothing
            Using checkCmd As New MySqlCommand(checkSql, conn)
                checkCmd.Parameters.AddWithValue("@eid", employeeId)
                checkCmd.Parameters.AddWithValue("@dt", schedDate.ToString("yyyy-MM-dd"))
                existingId = checkCmd.ExecuteScalar()
            End Using

            If existingId IsNot Nothing AndAlso Not IsDBNull(existingId) Then
                Dim updSql As String = "UPDATE schedule SET time = @tm, no_of_hours = @noh WHERE scheduleID = @sid;"
                Using updCmd As New MySqlCommand(updSql, conn)
                    updCmd.Parameters.AddWithValue("@tm", schedTime.ToString())
                    updCmd.Parameters.AddWithValue("@noh", hours)
                    updCmd.Parameters.AddWithValue("@sid", existingId)
                    Dim uRes As Boolean = updCmd.ExecuteNonQuery() > 0
                    If uRes Then
                        AddNotification(employeeId, $"Your work schedule for {schedDate:MMM dd, yyyy} was updated to {DateTime.Today.Add(schedTime):hh:mm tt} ({hours} hours).")
                    End If
                    Return uRes
                End Using
            Else
                Dim insSql As String = "INSERT INTO schedule (employeeID, date, time, no_of_hours) VALUES (@eid, @dt, @tm, @noh);"
                Using insCmd As New MySqlCommand(insSql, conn)
                    insCmd.Parameters.AddWithValue("@eid", employeeId)
                    insCmd.Parameters.AddWithValue("@dt", schedDate.ToString("yyyy-MM-dd"))
                    insCmd.Parameters.AddWithValue("@tm", schedTime.ToString())
                    insCmd.Parameters.AddWithValue("@noh", hours)
                    Dim iRes As Boolean = insCmd.ExecuteNonQuery() > 0
                    If iRes Then
                        AddNotification(employeeId, $"New work schedule registered for {schedDate:MMM dd, yyyy}: {DateTime.Today.Add(schedTime):hh:mm tt} ({hours} hours).")
                    End If
                    Return iRes
                End Using
            End If
        End Using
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
                    AddNotification(employeeId, $"Your {leaveType} Leave request for {dateFrom:MMM dd} - {dateTo:MMM dd, yyyy} has been submitted for review.")
                End If
                Return res
            End Using
        End Using
    End Function

    Public Shared Function GetLeaveRequests(employeeId As Integer) As List(Of LeaveRequestItem)
        Dim list As New List(Of LeaveRequestItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT leaveID, employeeID, leave_type, date_from, date_to, reason, status, created_at FROM leave_request WHERE employeeID = @eid ORDER BY created_at DESC;"
            Using cmd As New MySqlCommand(sql, conn)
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

    ''' <summary>
    ''' Guarded payroll query.
    ''' Allowed only if targetEmployeeId = CurrentUserId (with ReadOwnPayroll) OR caller has ReadAllPayroll.
    ''' Always logs ALLOWED (VIEW_SALARY) or DENIED (DENIED_ACCESS) without storing raw salary figures.
    ''' </summary>
    Public Shared Function GetPayrollByEmployee(targetEmployeeId As Integer) As PayrollBreakdown
        If Not CanReadSalaryFor(targetEmployeeId) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked payroll read for employee #{targetEmployeeId}")
            Throw New UnauthorizedAccessException("Access denied: You are not authorized to view this employee's payroll data.")
        End If

        LogAuditEvent("VIEW_SALARY", targetEmployeeId, "ALLOWED", $"Viewed payroll breakdown for employee #{targetEmployeeId} ({DateTime.UtcNow:MMM yyyy})")

        Dim pb As New PayrollBreakdown()
        Using conn = GetConnection()
            conn.Open()

            ' 1. Get base salary & employee level
            Dim empSql As String = "SELECT e.employeelevel, j.base_salary FROM employees e LEFT JOIN job_position j ON e.jobroleID = j.jobroleID WHERE e.employeeID = @eid LIMIT 1;"
            Using cmd As New MySqlCommand(empSql, conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        pb.BasicSalary = If(IsDBNull(reader("base_salary")), 25000.0, Convert.ToDouble(reader("base_salary")))
                        pb.JobType = If(IsDBNull(reader("employeelevel")), "Fixed", reader("employeelevel").ToString())
                    End If
                End Using
            End Using

            ' 2. Get deductions from payroll table if exists
            Dim paySql As String = "SELECT sss, philhealth, pagibig FROM payroll WHERE employeeID = @eid ORDER BY payID DESC LIMIT 1;"
            Using cmd As New MySqlCommand(paySql, conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        pb.SSS = If(IsDBNull(reader("sss")), pb.BasicSalary * 0.045, Convert.ToDouble(reader("sss")))
                        pb.PhilHealth = If(IsDBNull(reader("philhealth")), pb.BasicSalary * 0.02, Convert.ToDouble(reader("philhealth")))
                        pb.PagIbig = If(IsDBNull(reader("pagibig")), 200.0, Convert.ToDouble(reader("pagibig")))
                    Else
                        pb.SSS = Math.Round(pb.BasicSalary * 0.045, 2)
                        pb.PhilHealth = Math.Round(pb.BasicSalary * 0.025, 2)
                        pb.PagIbig = 200.0
                    End If
                End Using
            End Using

            ' 3. Calculate attendance hours & overtime/undertime
            Dim attSql As String = "SELECT timein, timeout FROM attendance WHERE employeeID = @eid AND timeout IS NOT NULL;"
            Dim totalHrs As Double = 0.0
            Dim otHrs As Double = 0.0
            Dim undertimeHrs As Double = 0.0

            Using cmd As New MySqlCommand(attSql, conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        If Not IsDBNull(reader("timein")) AndAlso Not IsDBNull(reader("timeout")) Then
                            Dim tIn As TimeSpan = reader.GetTimeSpan(reader.GetOrdinal("timein"))
                            Dim tOut As TimeSpan = reader.GetTimeSpan(reader.GetOrdinal("timeout"))
                            Dim diff As TimeSpan = tOut - tIn
                            If diff.TotalHours > 0 Then
                                Dim h As Double = diff.TotalHours
                                totalHrs += h
                                If h > 8.0 Then
                                    otHrs += (h - 8.0)
                                ElseIf h < 8.0 Then
                                    undertimeHrs += (8.0 - h)
                                End If
                            End If
                        End If
                    End While
                End Using
            End Using

            pb.TotalHoursWorked = Math.Round(totalHrs, 1)
            pb.OvertimeHours = Math.Round(otHrs, 1)

            Dim hourlyRate As Double = pb.BasicSalary / (22.0 * 8.0)
            pb.OvertimePay = Math.Round(otHrs * hourlyRate * 1.25, 2)

            ' Paid leave check
            Dim leaveSql As String = "SELECT COUNT(*) FROM leave_request WHERE employeeID = @eid AND status = 'Approved' AND leave_type = 'Paid';"
            Using cmd As New MySqlCommand(leaveSql, conn)
                cmd.Parameters.AddWithValue("@eid", targetEmployeeId)
                Dim approvedPaidLeaves As Long = Convert.ToInt64(cmd.ExecuteScalar())
                pb.PaidLeavePay = Math.Round(approvedPaidLeaves * (hourlyRate * 8.0), 2)
            End Using

            ' 13th month accrual (1/12th of base)
            pb.ThirteenthMonthPay = Math.Round(pb.BasicSalary / 12.0, 2)

            ' Holiday Pay
            pb.HolidayPay = Math.Round(hourlyRate * 8.0 * 0.5, 2)

            ' Gross
            pb.GrossEarnings = Math.Round(pb.BasicSalary + pb.OvertimePay + pb.PaidLeavePay + pb.HolidayPay, 2)

            ' Tardiness/Undertime deductions
            pb.AbsenceAndTardiness = Math.Round(undertimeHrs * hourlyRate, 2)

            ' Tax computation (Philippine TRAIN law model)
            Dim taxableIncome As Double = pb.GrossEarnings - (pb.SSS + pb.PhilHealth + pb.PagIbig)
            If taxableIncome <= 20833.0 Then
                pb.WithholdingTax = 0.0
            ElseIf taxableIncome <= 33333.0 Then
                pb.WithholdingTax = Math.Round((taxableIncome - 20833.0) * 0.15, 2)
            ElseIf taxableIncome <= 66667.0 Then
                pb.WithholdingTax = Math.Round(1875.0 + (taxableIncome - 33333.0) * 0.20, 2)
            Else
                pb.WithholdingTax = Math.Round(8541.67 + (taxableIncome - 66667.0) * 0.25, 2)
            End If

            pb.TotalDeductions = Math.Round(pb.SSS + pb.PhilHealth + pb.PagIbig + pb.AbsenceAndTardiness + pb.WithholdingTax, 2)
            pb.NetPay = Math.Round(pb.GrossEarnings - pb.TotalDeductions, 2)
        End Using

        Return pb
    End Function

    ''' <summary>
    ''' Backward-compatible wrapper that enforces the same RBAC guard and audit logging.
    ''' </summary>
    Public Shared Function GetPayrollData(employeeId As Integer) As PayrollBreakdown
        Return GetPayrollByEmployee(employeeId)
    End Function

    ''' <summary>
    ''' Guarded salary update. Requires Permission.ManageSalaries.
    ''' Never records the raw salary value in audit_logs.
    ''' </summary>
    Public Shared Function UpdateJobBaseSalary(jobRoleId As Integer, newBaseSalary As Double, Optional targetEmployeeId As Integer? = Nothing) As Boolean
        If Not UserSession.HasPermission(Permission.ManageSalaries) Then
            LogAuditEvent("DENIED_ACCESS", targetEmployeeId, "DENIED", $"Blocked salary update attempt for job role #{jobRoleId}")
            Throw New UnauthorizedAccessException("Access denied: Updating salaries requires ManageSalaries permission.")
        End If

        If newBaseSalary < 0 Then
            Throw New ArgumentOutOfRangeException(NameOf(newBaseSalary), "Base salary cannot be negative.")
        End If

        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "UPDATE job_position SET base_salary = @sal WHERE jobroleID = @jid;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@sal", newBaseSalary)
                cmd.Parameters.AddWithValue("@jid", jobRoleId)
                Dim updated As Boolean = cmd.ExecuteNonQuery() > 0
                If updated Then
                    LogAuditEvent("UPDATE_SALARY", targetEmployeeId, "ALLOWED", $"Updated base salary for job role #{jobRoleId}")
                End If
                Return updated
            End Using
        End Using
    End Function

    Public Shared Function GetNotifications(employeeId As Integer) As List(Of NotificationItem)
        CleanOldNotifications()
        Dim list As New List(Of NotificationItem)()
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "SELECT notifID, employeeID, message, is_read, created_at FROM notification WHERE employeeID = @eid ORDER BY created_at DESC, notifID DESC;"
            Using cmd As New MySqlCommand(sql, conn)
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
            Dim sql As String = "SELECT COUNT(*) FROM notification WHERE employeeID = @eid AND is_read = 0;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Return Convert.ToInt32(cmd.ExecuteScalar())
            End Using
        End Using
    End Function

    Public Shared Function MarkNotificationAsRead(notifId As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "UPDATE notification SET is_read = 1 WHERE notifID = @nid;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@nid", notifId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Function MarkAllNotificationsAsRead(employeeId As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "UPDATE notification SET is_read = 1 WHERE employeeID = @eid;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@eid", employeeId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Function DeleteNotification(notifId As Integer) As Boolean
        Using conn = GetConnection()
            conn.Open()
            Dim sql As String = "DELETE FROM notification WHERE notifID = @nid;"
            Using cmd As New MySqlCommand(sql, conn)
                cmd.Parameters.AddWithValue("@nid", notifId)
                Return cmd.ExecuteNonQuery() > 0
            End Using
        End Using
    End Function

    Public Shared Sub AddNotification(employeeId As Integer, message As String)
        Try
            Using conn = GetConnection()
                conn.Open()
                Dim sql As String = "INSERT INTO notification (employeeID, message, is_read, created_at) VALUES (@eid, @msg, 0, NOW());"
                Using cmd As New MySqlCommand(sql, conn)
                    cmd.Parameters.AddWithValue("@eid", employeeId)
                    cmd.Parameters.AddWithValue("@msg", message)
                    cmd.ExecuteNonQuery()
                End Using
            End Using
        Catch ex As Exception
            ' Silently continue if notification fails
        End Try
    End Sub

    Public Shared Sub CleanOldNotifications()
        Try
            Using conn = GetConnection()
                conn.Open()
                Dim sql As String = "DELETE FROM notification WHERE created_at < DATE_SUB(NOW(), INTERVAL 30 DAY);"
                Using cmd As New MySqlCommand(sql, conn)
                    cmd.ExecuteNonQuery()
                End Using
            End Using
        Catch ex As Exception
        End Try
    End Sub
End Class
