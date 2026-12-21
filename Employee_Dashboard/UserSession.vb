Imports System.Collections.Generic

Public Class UserSession
    Public Shared Property CurrentEmployee As Employee
    Public Shared Property CurrentUsername As String = ""
    Public Shared Property CurrentUserId As Integer = 0
    Public Shared Property CurrentRole As UserRole = UserRole.Employee
    Public Shared Property CurrentDepartmentId As Integer = 0
    Public Shared Property Permissions As New HashSet(Of Permission)()

    ' Backward-compatible string view of the active role
    Public Shared ReadOnly Property Role As String
        Get
            Return ToDbRoleString(CurrentRole)
        End Get
    End Property

    ' Centralized Role-to-Permission mapping (Least Privilege & Separation of Duties)
    Private Shared ReadOnly RolePermissions As New Dictionary(Of UserRole, Permission())() From {
        {UserRole.Employee, {
            Permission.ReadOwnProfile,
            Permission.EditOwnProfile,
            Permission.ClockInOut,
            Permission.ReadOwnSchedule,
            Permission.RequestShiftChange,
            Permission.ReadOwnPayroll
        }},
        {UserRole.Manager, {
            Permission.ReadOwnProfile,
            Permission.EditOwnProfile,
            Permission.ClockInOut,
            Permission.ReadOwnSchedule,
            Permission.RequestShiftChange,
            Permission.ReadTeamSchedules,
            Permission.AssignTeamShifts,
            Permission.ApproveLeaveRequests
        }},
        {UserRole.HrPayroll, {
            Permission.ReadOwnProfile,
            Permission.EditOwnProfile,
            Permission.ClockInOut,
            Permission.ReadOwnSchedule,
            Permission.RequestShiftChange,
            Permission.ReadOwnPayroll,
            Permission.ReadAllPayroll,
            Permission.ManageSalaries,
            Permission.RunPayroll
        }},
        {UserRole.ItAdmin, {
            Permission.ReadOwnProfile,
            Permission.EditOwnProfile,
            Permission.ClockInOut,
            Permission.ReadOwnSchedule,
            Permission.RequestShiftChange,
            Permission.ManageUsers,
            Permission.AssignRoles,
            Permission.ReadAuditLogs
        }}
    }

    Public Shared ReadOnly Property IsLoggedIn As Boolean
        Get
            Return CurrentUserId > 0 AndAlso CurrentEmployee IsNot Nothing
        End Get
    End Property

    ''' <summary>
    ''' Initializes the authenticated session and populates capability permissions for the role.
    ''' </summary>
    Public Shared Sub Initialize(emp As Employee, username As String)
        Clear()
        If emp Is Nothing Then Return

        CurrentEmployee = emp
        CurrentUsername = If(username, "").Trim()
        CurrentUserId = emp.EmployeeID
        CurrentRole = emp.Role
        CurrentDepartmentId = emp.DepartmentID

        Dim perms As Permission() = Nothing
        If RolePermissions.TryGetValue(emp.Role, perms) Then
            For Each p In perms
                Permissions.Add(p)
            Next
        End If
    End Sub

    ''' <summary>
    ''' Safely parses a database role string to UserRole. Defaults to lowest privilege (Employee).
    ''' </summary>
    Public Shared Function ParseRole(roleValue As String) As UserRole
        If String.IsNullOrWhiteSpace(roleValue) Then Return UserRole.Employee

        Select Case roleValue.Trim().ToLowerInvariant()
            Case "manager", "dept_manager", "supervisor"
                Return UserRole.Manager
            Case "hrpayroll", "hr_payroll", "hr", "payroll"
                Return UserRole.HrPayroll
            Case "itadmin", "it_admin", "admin", "sysadmin"
                Return UserRole.ItAdmin
            Case Else
                Return UserRole.Employee
        End Select
    End Function

    ''' <summary>
    ''' Converts a UserRole enum value to its canonical database string representation.
    ''' </summary>
    Public Shared Function ToDbRoleString(userRole As UserRole) As String
        Select Case userRole
            Case UserRole.Manager
                Return "manager"
            Case UserRole.HrPayroll
                Return "hr_payroll"
            Case UserRole.ItAdmin
                Return "it_admin"
            Case Else
                Return "employee"
        End Select
    End Function

    Public Shared Function HasPermission(perm As Permission) As Boolean
        If Not IsLoggedIn Then Return False
        Return Permissions IsNot Nothing AndAlso Permissions.Contains(perm)
    End Function

    Public Shared Function IsOwnerOrHasPermission(targetUserId As Integer, perm As Permission) As Boolean
        If Not IsLoggedIn Then Return False
        If targetUserId = CurrentUserId Then Return True
        Return HasPermission(perm)
    End Function

    Public Shared Function IsSameDepartment(targetDeptId As Integer) As Boolean
        If Not IsLoggedIn Then Return False
        Return CurrentDepartmentId > 0 AndAlso CurrentDepartmentId = targetDeptId
    End Function

    Public Shared Sub Clear()
        CurrentEmployee = Nothing
        CurrentUsername = ""
        CurrentUserId = 0
        CurrentRole = UserRole.Employee
        CurrentDepartmentId = 0
        If Permissions IsNot Nothing Then
            Permissions.Clear()
        Else
            Permissions = New HashSet(Of Permission)()
        End If
    End Sub
End Class
