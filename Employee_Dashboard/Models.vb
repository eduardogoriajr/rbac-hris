Imports System.ComponentModel

Public Enum UserRole
    Employee
    Manager
    HrPayroll
    ItAdmin
End Enum

Public Enum Permission
    ReadOwnProfile
    EditOwnProfile
    ClockInOut
    ReadOwnSchedule
    RequestShiftChange
    ReadOwnPayroll
    ReadTeamSchedules
    AssignTeamShifts
    ApproveLeaveRequests
    ReadAllPayroll
    ManageSalaries
    RunPayroll
    ManageUsers
    AssignRoles
    ReadAuditLogs
End Enum

Public Class Employee
    Public Property EmployeeID As Integer
    Public Property DepartmentID As Integer
    Public Property DepartmentName As String = "General"
    Public Property JobRoleID As Integer
    Public Property JobTitle As String = "Employee"
    Public Property Role As UserRole = UserRole.Employee
    Public Property FirstName As String = ""
    Public Property LastName As String = ""
    Public Property Email As String = ""
    Public Property Contact As String = ""
    Public Property Status As String = "active"
    Public Property EmployeeLevel As String = "Fixed"
    Public Property BaseSalary As Double = 0.0

    Public ReadOnly Property FullName As String
        Get
            Return $"{FirstName} {LastName}".Trim()
        End Get
    End Property

    Public ReadOnly Property StatusBadgeColor As String
        Get
            Select Case Status.ToLower()
                Case "active"
                    Return "#10B981" ' Green
                Case "on leave"
                    Return "#F59E0B" ' Amber
                Case Else
                    Return "#6B7280" ' Gray
            End Select
        End Get
    End Property
End Class

Public Class AttendanceItem
    Public Property AttendanceID As Integer
    Public Property EmployeeID As Integer
    Public Property RecordDate As Date
    Public Property TimeIn As TimeSpan?
    Public Property TimeOut As TimeSpan?
    Public Property ScheduledHours As Double = 8.0
    Public Property Status As String = "On Time"

    Public ReadOnly Property FormattedDate As String
        Get
            Return RecordDate.ToString("MMM dd, yyyy (ddd)")
        End Get
    End Property

    Public ReadOnly Property TimeInDisplay As String
        Get
            If TimeIn.HasValue Then
                Dim dt As DateTime = DateTime.Today.Add(TimeIn.Value)
                Return dt.ToString("hh:mm tt")
            Else
                Return "--:--"
            End If
        End Get
    End Property

    Public ReadOnly Property TimeOutDisplay As String
        Get
            If TimeOut.HasValue AndAlso TimeOut.Value.TotalSeconds > 0 Then
                Dim dt As DateTime = DateTime.Today.Add(TimeOut.Value)
                Return dt.ToString("hh:mm tt")
            ElseIf TimeIn.HasValue Then
                Return "Clocked In"
            Else
                Return "--:--"
            End If
        End Get
    End Property

    Public ReadOnly Property HoursWorked As Double
        Get
            If TimeIn.HasValue AndAlso TimeOut.HasValue AndAlso TimeOut.Value.TotalSeconds > 0 Then
                Dim diff As TimeSpan = TimeOut.Value - TimeIn.Value
                If diff.TotalHours < 0 Then
                    diff = diff.Add(TimeSpan.FromHours(24))
                End If
                Return Math.Round(diff.TotalHours, 1)
            Else
                Return 0.0
            End If
        End Get
    End Property

    Public ReadOnly Property HoursDisplay As String
        Get
            If TimeIn.HasValue AndAlso TimeOut.HasValue AndAlso TimeOut.Value.TotalSeconds > 0 Then
                Return $"{HoursWorked:F1} hrs"
            ElseIf TimeIn.HasValue Then
                Return "In Progress"
            Else
                Return "0.0 hrs"
            End If
        End Get
    End Property

    Public ReadOnly Property StatusBadgeColor As String
        Get
            Select Case Status.ToLower()
                Case "on time"
                    Return "#10B981" ' Emerald
                Case "overtime"
                    Return "#3B82F6" ' Blue
                Case "undertime"
                    Return "#F59E0B" ' Amber
                Case "on leave"
                    Return "#8B5CF6" ' Purple
                Case "absent"
                    Return "#EF4444" ' Red
                Case Else
                    Return "#6B7280"
            End Select
        End Get
    End Property
End Class

Public Class ScheduleItem
    Public Property ScheduleID As Integer
    Public Property EmployeeID As Integer
    Public Property SchedDate As Date
    Public Property SchedTime As TimeSpan
    Public Property NoOfHours As Integer

    Public ReadOnly Property FormattedDate As String
        Get
            Return SchedDate.ToString("yyyy-MM-dd (dddd)")
        End Get
    End Property

    Public ReadOnly Property TimeDisplay As String
        Get
            Dim startDt As DateTime = DateTime.Today.Add(SchedTime)
            Dim endDt As DateTime = startDt.AddHours(NoOfHours)
            Return $"{startDt:hh:mm tt} - {endDt:hh:mm tt} ({NoOfHours} hrs)"
        End Get
    End Property
End Class

Public Class ScheduleTemplateItem
    Public Property TemplateID As Integer
    Public Property Label As String
    Public Property StartTime As TimeSpan
    Public Property NoOfHours As Integer

    Public ReadOnly Property DisplayString As String
        Get
            Dim startDt As DateTime = DateTime.Today.Add(StartTime)
            Dim endDt As DateTime = startDt.AddHours(NoOfHours)
            Return $"{Label} ({startDt:hh:mm tt} - {endDt:hh:mm tt}, {NoOfHours} hrs)"
        End Get
    End Property
End Class

Public Class LeaveRequestItem
    Public Property LeaveID As Integer
    Public Property EmployeeID As Integer
    Public Property LeaveType As String = "Paid"
    Public Property DateFrom As Date
    Public Property DateTo As Date
    Public Property Reason As String = ""
    Public Property Status As String = "Pending"
    Public Property CreatedAt As DateTime

    Public ReadOnly Property StatusBg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#ECFDF5"
                Case "rejected"
                    Return "#FEF2F2"
                Case Else
                    Return "#FFFBEB"
            End Select
        End Get
    End Property

    Public ReadOnly Property StatusFg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#065F46"
                Case "rejected"
                    Return "#991B1B"
                Case Else
                    Return "#92400E"
            End Select
        End Get
    End Property

    Public ReadOnly Property DateRangeDisplay As String
        Get
            Return $"{DateFrom:MMM dd, yyyy} to {DateTo:MMM dd, yyyy}"
        End Get
    End Property

    Public ReadOnly Property StatusBadgeColor As String
        Get
            Select Case Status.ToLower()
                Case "approved"
                    Return "#10B981"
                Case "rejected"
                    Return "#EF4444"
                Case Else
                    Return "#F59E0B"
            End Select
        End Get
    End Property
End Class

Public Class NotificationItem
    Public Property NotifID As Integer
    Public Property EmployeeID As Integer
    Public Property Message As String = ""
    Public Property IsRead As Boolean = False
    Public Property CreatedAt As DateTime

    Public ReadOnly Property FormattedDate As String
        Get
            Return CreatedAt.ToString("MMM dd, yyyy hh:mm tt")
        End Get
    End Property

    Public ReadOnly Property CardOpacity As Double
        Get
            Return If(IsRead, 0.7, 1.0)
        End Get
    End Property

    Public ReadOnly Property StatusText As String
        Get
            Return If(IsRead, "Read", "New")
        End Get
    End Property

    Public ReadOnly Property StatusBadgeColor As String
        Get
            Return If(IsRead, "#9CA3AF", "#9E156E")
        End Get
    End Property

    Public ReadOnly Property MarkReadVisibility As Visibility
        Get
            Return If(IsRead, Visibility.Collapsed, Visibility.Visible)
        End Get
    End Property
End Class

Public Class PayrollBreakdown
    Public Property BasicSalary As Double
    Public Property TotalHoursWorked As Double
    Public Property OvertimeHours As Double
    Public Property OvertimePay As Double
    Public Property PaidLeavePay As Double
    Public Property ThirteenthMonthPay As Double
    Public Property HolidayPay As Double
    Public Property GrossEarnings As Double

    ' Deductions
    Public Property SSS As Double
    Public Property PhilHealth As Double
    Public Property PagIbig As Double
    Public Property AbsenceAndTardiness As Double
    Public Property WithholdingTax As Double
    Public Property TotalDeductions As Double

    ' Net Pay
    Public Property NetPay As Double
    Public Property JobType As String = "Fixed"
End Class

Public Class AuditLogEntry
    Public ReadOnly Property LogId As Integer
    Public ReadOnly Property TimestampUtc As String
    Public ReadOnly Property ActorUserId As Integer
    Public ReadOnly Property ActorRole As UserRole
    Public ReadOnly Property ActionType As String
    Public ReadOnly Property TargetUserId As Integer?
    Public ReadOnly Property Outcome As String
    Public ReadOnly Property Details As String

    Public ReadOnly Property OutcomeBg As String
        Get
            Return If(String.Equals(Outcome, "ALLOWED", StringComparison.OrdinalIgnoreCase), "#ECFDF5", "#FEF2F2")
        End Get
    End Property

    Public ReadOnly Property OutcomeFg As String
        Get
            Return If(String.Equals(Outcome, "ALLOWED", StringComparison.OrdinalIgnoreCase), "#065F46", "#991B1B")
        End Get
    End Property

    Public Sub New(logId As Integer,
                   timestampUtc As String,
                   actorUserId As Integer,
                   actorRole As UserRole,
                   actionType As String,
                   targetUserId As Integer?,
                   outcome As String,
                   details As String)
        Me.LogId = logId
        Me.TimestampUtc = timestampUtc
        Me.ActorUserId = actorUserId
        Me.ActorRole = actorRole
        Me.ActionType = actionType
        Me.TargetUserId = targetUserId
        Me.Outcome = outcome
        Me.Details = details
    End Sub
End Class

Public Class UserRoleRecord
    Public Property EmployeeID As Integer
    Public Property Username As String = ""
    Public Property FullName As String = ""
    Public Property DepartmentID As Integer
    Public Property DepartmentName As String = ""
    Public Property JobTitle As String = ""
    Public Property CurrentRole As UserRole = UserRole.Employee

    Public ReadOnly Property RoleDisplay As String
        Get
            Return UserSession.ToDbRoleString(CurrentRole)
        End Get
    End Property
End Class

Public Class DepartmentOption
    Public Property DepartmentID As Integer
    Public Property DepartmentName As String = ""
End Class

Public Class AccountRequestItem
    Public Property RequestID As Integer
    Public Property FullName As String = ""
    Public Property Email As String = ""
    Public Property Contact As String = ""
    Public Property Username As String = ""
    Public Property Status As String = "Pending"
    Public Property CreatedAt As DateTime

    Public ReadOnly Property CreatedDisplay As String
        Get
            Return CreatedAt.ToString("yyyy-MM-dd HH:mm")
        End Get
    End Property

    Public ReadOnly Property StatusBg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#ECFDF5"
                Case "rejected"
                    Return "#FEF2F2"
                Case Else
                    Return "#FFFBEB"
            End Select
        End Get
    End Property

    Public ReadOnly Property StatusFg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#065F46"
                Case "rejected"
                    Return "#991B1B"
                Case Else
                    Return "#92400E"
            End Select
        End Get
    End Property
End Class

Public Class TeamMemberRow
    Public Property EmployeeID As Integer
    Public Property FullName As String = ""
    Public Property DepartmentID As Integer
    Public Property JobTitle As String = ""
    Public Property Status As String = "active"

    Public ReadOnly Property DisplayLabel As String
        Get
            Return $"#{EmployeeID} - {FullName} ({JobTitle})"
        End Get
    End Property
End Class

Public Class TeamLeaveRequestRow
    Public Property LeaveID As Integer
    Public Property EmployeeID As Integer
    Public Property EmployeeName As String = ""
    Public Property LeaveType As String = "Paid"
    Public Property DateFrom As Date
    Public Property DateTo As Date
    Public Property Reason As String = ""
    Public Property Status As String = "Pending"

    Public ReadOnly Property StatusBg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#ECFDF5"
                Case "rejected"
                    Return "#FEF2F2"
                Case Else
                    Return "#FFFBEB"
            End Select
        End Get
    End Property

    Public ReadOnly Property StatusFg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#065F46"
                Case "rejected"
                    Return "#991B1B"
                Case Else
                    Return "#92400E"
            End Select
        End Get
    End Property

    Public ReadOnly Property DateRangeDisplay As String
        Get
            Return $"{DateFrom:MMM dd, yyyy} - {DateTo:MMM dd, yyyy}"
        End Get
    End Property
End Class

Public Class PayrollAdminRow
    Public Property EmployeeID As Integer
    Public Property JobRoleID As Integer
    Public Property FullName As String = ""
    Public Property DepartmentName As String = ""
    Public Property JobTitle As String = ""
    Public Property BaseSalary As Double
    Public Property SSS As Double
    Public Property PhilHealth As Double
    Public Property PagIbig As Double

    Public ReadOnly Property WithholdingTax As Double
        Get
            Dim taxable As Double = Math.Max(0.0, BaseSalary - (SSS + PhilHealth + PagIbig))
            If taxable <= 20833.0 Then
                Return 0.0
            ElseIf taxable <= 33333.0 Then
                Return Math.Round((taxable - 20833.0) * 0.15, 2)
            ElseIf taxable <= 66667.0 Then
                Return Math.Round(1875.0 + (taxable - 33333.0) * 0.2, 2)
            Else
                Return Math.Round(8541.67 + (taxable - 66667.0) * 0.25, 2)
            End If
        End Get
    End Property

    Public ReadOnly Property NetPayEstimate As Double
        Get
            Return Math.Round(BaseSalary - (SSS + PhilHealth + PagIbig + WithholdingTax), 2)
        End Get
    End Property
End Class

Public Class JobPositionOption
    Public Property JobRoleID As Integer
    Public Property JobTitle As String = ""
End Class

Public Class PayrollPeriodItem
    Public Property PayID As Integer
    Public Property EmployeeID As Integer
    Public Property PeriodStart As Date
    Public Property PeriodEnd As Date
    Public Property BasicSalary As Double
    Public Property OvertimeHours As Double
    Public Property UndertimeHours As Double
    Public Property GrossPay As Double
    Public Property SSS As Double
    Public Property PhilHealth As Double
    Public Property PagIbig As Double
    Public Property WithholdingTax As Double
    Public Property NetPay As Double
    Public Property Status As String = "Draft"

    Public ReadOnly Property PeriodLabel As String
        Get
            Return $"{PeriodStart:MMM dd, yyyy} - {PeriodEnd:MMM dd, yyyy} ({Status})"
        End Get
    End Property
End Class

Public Class AttendanceCorrectionRow
    Public Property CorrectionID As Integer
    Public Property AttendanceID As Integer
    Public Property EmployeeID As Integer
    Public Property EmployeeName As String = ""
    Public Property RecordDate As Date
    Public Property RequestedTimeIn As TimeSpan?
    Public Property RequestedTimeOut As TimeSpan?
    Public Property Reason As String = ""
    Public Property Status As String = "Pending"
    Public Property CreatedAt As DateTime

    Public ReadOnly Property DateDisplay As String
        Get
            Return RecordDate.ToString("MMM dd, yyyy")
        End Get
    End Property

    Public ReadOnly Property RequestedInDisplay As String
        Get
            Return If(RequestedTimeIn.HasValue, DateTime.Today.Add(RequestedTimeIn.Value).ToString("hh:mm tt"), "--:--")
        End Get
    End Property

    Public ReadOnly Property RequestedOutDisplay As String
        Get
            Return If(RequestedTimeOut.HasValue, DateTime.Today.Add(RequestedTimeOut.Value).ToString("hh:mm tt"), "--:--")
        End Get
    End Property

    Public ReadOnly Property StatusBg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#ECFDF5"
                Case "rejected"
                    Return "#FEF2F2"
                Case Else
                    Return "#FFFBEB"
            End Select
        End Get
    End Property

    Public ReadOnly Property StatusFg As String
        Get
            Select Case Status.ToLowerInvariant()
                Case "approved"
                    Return "#065F46"
                Case "rejected"
                    Return "#991B1B"
                Case Else
                    Return "#92400E"
            End Select
        End Get
    End Property
End Class

Public Class PerformanceReviewRow
    Public Property PerformanceID As Integer
    Public Property EmployeeID As Integer
    Public Property Rating As Integer
    Public Property ReviewText As String = ""

    Public ReadOnly Property RatingDisplay As String
        Get
            Return $"{Rating} / 5"
        End Get
    End Property
End Class
