Public Class Schedule
    Private ReadOnly _parentDash As Dashboard
    Private _templates As List(Of ScheduleTemplateItem)
    Private _schedules As New List(Of ScheduleItem)()
    Private _leaves As New List(Of LeaveRequestItem)()
    Private _calendarMonth As New Date(DateTime.Today.Year, DateTime.Today.Month, 1)

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Sub New(parentDashboard As Dashboard)
        InitializeComponent()
        _parentDash = parentDashboard
    End Sub

    Private Sub Schedule_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        dpSchedDate.SelectedDate = DateTime.Today.AddDays(1)
        dpLeaveFrom.SelectedDate = DateTime.Today.AddDays(1)
        dpLeaveTo.SelectedDate = DateTime.Today.AddDays(1)

        ApplyEmployeeLevelMode()
        LoadScheduleData()
        LoadAttendanceData()
        LoadLeaveData()
        RenderCalendar()
    End Sub

    Private Sub ApplyEmployeeLevelMode()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Dim isFlexible As Boolean = String.Equals(emp.EmployeeLevel, "Flexible", StringComparison.OrdinalIgnoreCase)
        pnlOpenShiftsCard.Visibility = If(isFlexible, Visibility.Visible, Visibility.Collapsed)
        pnlFixedScheduleInfo.Visibility = If(isFlexible, Visibility.Collapsed, Visibility.Visible)
        lblScheduleSubtitle.Text = If(isFlexible,
                                      "Flexible schedule · Live calendar, open shift signup, attendance, and leave requests",
                                      "Fixed schedule · Live calendar, assigned shifts, attendance, and leave requests")
    End Sub

    Private Sub SetActiveTab(tabIndex As Integer)
        pnlCalendarView.Visibility = If(tabIndex = 0, Visibility.Visible, Visibility.Collapsed)
        pnlScheduleView.Visibility = If(tabIndex = 1, Visibility.Visible, Visibility.Collapsed)
        pnlAttendanceView.Visibility = If(tabIndex = 2, Visibility.Visible, Visibility.Collapsed)
        pnlLeaveView.Visibility = If(tabIndex = 3, Visibility.Visible, Visibility.Collapsed)

        Dim accentBrush As Brush = New SolidColorBrush(Color.FromRgb(29, 78, 216))
        Dim mutedBrush As Brush = New SolidColorBrush(Color.FromRgb(71, 85, 105))

        tabBtnCalendar.Background = If(tabIndex = 0, accentBrush, Brushes.Transparent)
        tabBtnCalendar.Foreground = If(tabIndex = 0, Brushes.White, mutedBrush)

        tabBtnSchedule.Background = If(tabIndex = 1, accentBrush, Brushes.Transparent)
        tabBtnSchedule.Foreground = If(tabIndex = 1, Brushes.White, mutedBrush)

        tabBtnAttendance.Background = If(tabIndex = 2, accentBrush, Brushes.Transparent)
        tabBtnAttendance.Foreground = If(tabIndex = 2, Brushes.White, mutedBrush)

        tabBtnLeave.Background = If(tabIndex = 3, accentBrush, Brushes.Transparent)
        tabBtnLeave.Foreground = If(tabIndex = 3, Brushes.White, mutedBrush)

        If tabIndex = 0 Then RenderCalendar()
    End Sub

    Private Sub tabBtnCalendar_Click(sender As Object, e As RoutedEventArgs) Handles tabBtnCalendar.Click
        SetActiveTab(0)
    End Sub

    Private Sub tabBtnSchedule_Click(sender As Object, e As RoutedEventArgs) Handles tabBtnSchedule.Click
        SetActiveTab(1)
    End Sub

    Private Sub tabBtnAttendance_Click(sender As Object, e As RoutedEventArgs) Handles tabBtnAttendance.Click
        SetActiveTab(2)
    End Sub

    Private Sub tabBtnLeave_Click(sender As Object, e As RoutedEventArgs) Handles tabBtnLeave.Click
        SetActiveTab(3)
    End Sub

    Private Sub btnGoToLeave_Click(sender As Object, e As RoutedEventArgs) Handles btnGoToLeave.Click
        SetActiveTab(3)
    End Sub

    Private Sub btnPrevMonth_Click(sender As Object, e As RoutedEventArgs) Handles btnPrevMonth.Click
        _calendarMonth = _calendarMonth.AddMonths(-1)
        RenderCalendar()
    End Sub

    Private Sub btnNextMonth_Click(sender As Object, e As RoutedEventArgs) Handles btnNextMonth.Click
        _calendarMonth = _calendarMonth.AddMonths(1)
        RenderCalendar()
    End Sub

    Private Sub RenderCalendar()
        If ugCalendar Is Nothing Then Return
        lblCalMonth.Text = _calendarMonth.ToString("MMMM yyyy")
        ugCalendar.Children.Clear()

        Dim firstOfMonth As New Date(_calendarMonth.Year, _calendarMonth.Month, 1)
        Dim startOffset As Integer = CInt(firstOfMonth.DayOfWeek)
        Dim gridStart As Date = firstOfMonth.AddDays(-startOffset)

        For i As Integer = 0 To 41
            Dim dayDate As Date = gridStart.AddDays(i)
            Dim inMonth As Boolean = (dayDate.Month = _calendarMonth.Month AndAlso dayDate.Year = _calendarMonth.Year)
            Dim isToday As Boolean = (dayDate.Date = DateTime.Today)

            Dim cell As New Border() With {
                .BorderBrush = New SolidColorBrush(If(isToday, Color.FromRgb(29, 78, 216), Color.FromRgb(226, 232, 240))),
                .BorderThickness = New Thickness(If(isToday, 1.5, 0.5)),
                .Background = New SolidColorBrush(If(inMonth, Colors.White, Color.FromRgb(248, 250, 252))),
                .MinHeight = 76,
                .Padding = New Thickness(6, 4, 6, 4),
                .Margin = New Thickness(1)
            }

            Dim stack As New StackPanel()
            stack.Children.Add(New TextBlock() With {
                .Text = dayDate.Day.ToString(),
                .FontSize = 11,
                .FontWeight = If(isToday, FontWeights.Bold, FontWeights.Medium),
                .Foreground = New SolidColorBrush(If(isToday, Color.FromRgb(29, 78, 216), If(inMonth, Color.FromRgb(15, 23, 42), Color.FromRgb(148, 163, 184)))),
                .Margin = New Thickness(0, 0, 0, 3)
            })

            For Each s In _schedules.Where(Function(x) x.SchedDate.Date = dayDate.Date)
                Dim startDt As DateTime = DateTime.Today.Add(s.SchedTime)
                Dim chip As New Border() With {
                    .Background = New SolidColorBrush(Color.FromRgb(239, 246, 255)),
                    .BorderBrush = New SolidColorBrush(Color.FromRgb(191, 219, 254)),
                    .BorderThickness = New Thickness(1),
                    .CornerRadius = New CornerRadius(3),
                    .Padding = New Thickness(4, 2, 4, 2),
                    .Margin = New Thickness(0, 0, 0, 2)
                }
                chip.Child = New TextBlock() With {
                    .Text = $"{startDt:hh:mm tt} ({s.NoOfHours}h)",
                    .FontSize = 9,
                    .FontWeight = FontWeights.SemiBold,
                    .Foreground = New SolidColorBrush(Color.FromRgb(29, 78, 216)),
                    .TextTrimming = TextTrimming.CharacterEllipsis
                }
                stack.Children.Add(chip)
            Next

            For Each lv In _leaves.Where(Function(x) dayDate.Date >= x.DateFrom.Date AndAlso dayDate.Date <= x.DateTo.Date AndAlso Not String.Equals(x.Status, "Rejected", StringComparison.OrdinalIgnoreCase))
                Dim approved As Boolean = String.Equals(lv.Status, "Approved", StringComparison.OrdinalIgnoreCase)
                Dim lvChip As New Border() With {
                    .Background = New SolidColorBrush(If(approved, Color.FromRgb(236, 253, 245), Color.FromRgb(255, 251, 235))),
                    .BorderBrush = New SolidColorBrush(If(approved, Color.FromRgb(167, 243, 208), Color.FromRgb(253, 230, 138))),
                    .BorderThickness = New Thickness(1),
                    .CornerRadius = New CornerRadius(3),
                    .Padding = New Thickness(4, 2, 4, 2),
                    .Margin = New Thickness(0, 0, 0, 2)
                }
                lvChip.Child = New TextBlock() With {
                    .Text = $"{lv.LeaveType} ({lv.Status})",
                    .FontSize = 9,
                    .FontWeight = FontWeights.SemiBold,
                    .Foreground = New SolidColorBrush(If(approved, Color.FromRgb(6, 95, 70), Color.FromRgb(146, 64, 14))),
                    .TextTrimming = TextTrimming.CharacterEllipsis
                }
                stack.Children.Add(lvChip)
            Next

            cell.Child = stack
            ugCalendar.Children.Add(cell)
        Next
    End Sub

    Private Sub dpSchedDate_SelectedDateChanged(sender As Object, e As SelectionChangedEventArgs) Handles dpSchedDate.SelectedDateChanged
        CheckShiftConflictHint()
    End Sub

    Private Sub CheckShiftConflictHint()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing OrElse Not dpSchedDate.SelectedDate.HasValue Then
            lblShiftConflictHint.Visibility = Visibility.Collapsed
            Return
        End If

        Try
            If DatabaseHelper.HasApprovedLeaveOnDate(emp.EmployeeID, dpSchedDate.SelectedDate.Value) Then
                lblShiftConflictHint.Text = "Blocked: you have an approved leave on this date."
                lblShiftConflictHint.Visibility = Visibility.Visible
            ElseIf DatabaseHelper.ScheduleExists(emp.EmployeeID, dpSchedDate.SelectedDate.Value) Then
                lblShiftConflictHint.Text = "Conflict: a shift is already scheduled on this date."
                lblShiftConflictHint.Visibility = Visibility.Visible
            Else
                lblShiftConflictHint.Visibility = Visibility.Collapsed
            End If
        Catch ex As Exception
            lblShiftConflictHint.Visibility = Visibility.Collapsed
        End Try
    End Sub

    Public Sub LoadScheduleData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            _templates = DatabaseHelper.GetAvailableScheduleTemplates()
            cbSchedTemplate.ItemsSource = _templates
            If _templates.Count > 0 Then cbSchedTemplate.SelectedIndex = 0
        Catch ex As Exception
        End Try

        Try
            _schedules = DatabaseHelper.GetUpcomingSchedules(emp.EmployeeID)
            If _schedules IsNot Nothing AndAlso _schedules.Count > 0 Then
                icSchedules.ItemsSource = _schedules
                lblNoSchedules.Visibility = Visibility.Collapsed
            Else
                icSchedules.ItemsSource = Nothing
                lblNoSchedules.Visibility = Visibility.Visible
            End If
        Catch ex As Exception
            lblNoSchedules.Visibility = Visibility.Visible
        End Try

        CheckShiftConflictHint()
    End Sub

    Public Sub LoadAttendanceData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            Dim records = DatabaseHelper.GetAttendanceRecords(emp.EmployeeID)
            If records IsNot Nothing AndAlso records.Count > 0 Then
                dgFullAttendance.ItemsSource = records
                lblNoFullAttendance.Visibility = Visibility.Collapsed

                Dim onTimeCount As Integer = 0, otCount As Integer = 0, utCount As Integer = 0
                Dim totalHrs As Double = 0.0
                For Each r In records
                    If r.Status.Equals("On Time", StringComparison.OrdinalIgnoreCase) Then onTimeCount += 1
                    If r.Status.Equals("Overtime", StringComparison.OrdinalIgnoreCase) Then otCount += 1
                    If r.Status.Equals("Undertime", StringComparison.OrdinalIgnoreCase) Then utCount += 1
                    totalHrs += r.HoursWorked
                Next
                lblCountOnTime.Text = onTimeCount.ToString()
                lblCountOvertime.Text = otCount.ToString()
                lblCountUndertime.Text = utCount.ToString()
                lblTotalAttendanceHours.Text = $"{totalHrs:F1} hrs"
            Else
                dgFullAttendance.ItemsSource = Nothing
                lblNoFullAttendance.Visibility = Visibility.Visible
            End If
        Catch ex As Exception
            lblNoFullAttendance.Visibility = Visibility.Visible
        End Try
    End Sub

    Public Sub LoadLeaveData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            _leaves = DatabaseHelper.GetLeaveRequests(emp.EmployeeID)
            If _leaves IsNot Nothing AndAlso _leaves.Count > 0 Then
                icLeaveRequests.ItemsSource = _leaves
                lblNoLeaves.Visibility = Visibility.Collapsed
            Else
                icLeaveRequests.ItemsSource = Nothing
                lblNoLeaves.Visibility = Visibility.Visible
            End If
        Catch ex As Exception
            lblNoLeaves.Visibility = Visibility.Visible
        End Try
    End Sub

    Private Sub btnRegisterSched_Click(sender As Object, e As RoutedEventArgs) Handles btnRegisterSched.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        If Not String.Equals(emp.EmployeeLevel, "Flexible", StringComparison.OrdinalIgnoreCase) Then
            MessageBox.Show("Only Flexible schedule employees can self-register for open shifts.", "Restricted", MessageBoxButton.OK, MessageBoxImage.Information)
            Return
        End If
        If Not dpSchedDate.SelectedDate.HasValue Then Return
        Dim selectedTemplate = TryCast(cbSchedTemplate.SelectedItem, ScheduleTemplateItem)
        If selectedTemplate Is Nothing Then Return

        Dim targetDate As Date = dpSchedDate.SelectedDate.Value
        Try
            If DatabaseHelper.RegisterSchedule(emp.EmployeeID, targetDate, selectedTemplate.StartTime, selectedTemplate.NoOfHours) Then
                DatabaseHelper.LogAuditEvent("ASSIGN_SHIFT", emp.EmployeeID, "ALLOWED", $"Flexible self-signup on {targetDate:yyyy-MM-dd} ({selectedTemplate.Label})")
                MessageBox.Show($"Signed up for {selectedTemplate.Label} on {targetDate:MMM dd, yyyy}.", "Shift Registered", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadScheduleData()
                RenderCalendar()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Schedule Conflict", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub

    Private Sub btnSubmitCorrection_Click(sender As Object, e As RoutedEventArgs) Handles btnSubmitCorrection.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        Dim att = TryCast(dgFullAttendance.SelectedItem, AttendanceItem)
        If emp Is Nothing OrElse att Is Nothing Then
            MessageBox.Show("Select an attendance record from the table first.", "Selection Required", MessageBoxButton.OK, MessageBoxImage.Information)
            Return
        End If

        Dim reqIn As TimeSpan? = Nothing
        Dim reqOut As TimeSpan? = Nothing
        Dim parsedIn As TimeSpan, parsedOut As TimeSpan
        If TimeSpan.TryParse(txtCorrTimeIn.Text.Trim(), parsedIn) Then reqIn = parsedIn
        If TimeSpan.TryParse(txtCorrTimeOut.Text.Trim(), parsedOut) Then reqOut = parsedOut

        Dim reason As String = txtCorrReason.Text.Trim()
        If String.IsNullOrWhiteSpace(reason) Then
            MessageBox.Show("Enter a reason for the attendance correction.", "Reason Required", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Try
            If DatabaseHelper.SubmitAttendanceCorrection(att.AttendanceID, emp.EmployeeID, reqIn, reqOut, reason) Then
                MessageBox.Show("Attendance correction request submitted to your manager.", "Submitted", MessageBoxButton.OK, MessageBoxImage.Information)
                txtCorrReason.Clear()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub btnSubmitLeave_Click(sender As Object, e As RoutedEventArgs) Handles btnSubmitLeave.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing OrElse Not dpLeaveFrom.SelectedDate.HasValue OrElse Not dpLeaveTo.SelectedDate.HasValue Then Return

        Dim dFrom As Date = dpLeaveFrom.SelectedDate.Value
        Dim dTo As Date = dpLeaveTo.SelectedDate.Value
        If dTo < dFrom Then
            MessageBox.Show("End date cannot be earlier than start date.", "Invalid Dates", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim reason As String = txtLeaveReason.Text.Trim()
        If String.IsNullOrWhiteSpace(reason) Then
            MessageBox.Show("Provide a reason for your leave request.", "Reason Required", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim selectedTypeItem = TryCast(cbLeaveType.SelectedItem, ComboBoxItem)
        Dim leaveType As String = If(selectedTypeItem IsNot Nothing, selectedTypeItem.Content.ToString(), "Paid")

        Try
            If DatabaseHelper.SubmitLeaveRequest(emp.EmployeeID, leaveType, dFrom, dTo, reason) Then
                MessageBox.Show($"Submitted {leaveType} leave request.", "Submitted", MessageBoxButton.OK, MessageBoxImage.Information)
                txtLeaveReason.Clear()
                LoadLeaveData()
                RenderCalendar()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            End If
        Catch ex As Exception
            MessageBox.Show("Error submitting leave request: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub
End Class
