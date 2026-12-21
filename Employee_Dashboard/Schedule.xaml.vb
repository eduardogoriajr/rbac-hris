Public Class Schedule
    Private ReadOnly _parentDash As Dashboard
    Private _templates As List(Of ScheduleTemplateItem)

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

        LoadScheduleData()
        LoadAttendanceData()
        LoadLeaveData()
    End Sub

    Private Sub SetActiveTab(tabIndex As Integer)
        ' 0: Schedule, 1: Attendance, 2: Leave
        pnlScheduleView.Visibility = If(tabIndex = 0, Visibility.Visible, Visibility.Collapsed)
        pnlAttendanceView.Visibility = If(tabIndex = 1, Visibility.Visible, Visibility.Collapsed)
        pnlLeaveView.Visibility = If(tabIndex = 2, Visibility.Visible, Visibility.Collapsed)

        Dim pinkActive As Brush = New SolidColorBrush(Color.FromRgb(158, 21, 110))
        Dim normalBrush As Brush = New SolidColorBrush(Color.FromRgb(75, 85, 99))

        tabBtnSchedule.Background = If(tabIndex = 0, pinkActive, Brushes.Transparent)
        tabBtnSchedule.Foreground = If(tabIndex = 0, Brushes.White, normalBrush)
        tabBtnSchedule.FontWeight = If(tabIndex = 0, FontWeights.Bold, FontWeights.SemiBold)

        tabBtnAttendance.Background = If(tabIndex = 1, pinkActive, Brushes.Transparent)
        tabBtnAttendance.Foreground = If(tabIndex = 1, Brushes.White, normalBrush)
        tabBtnAttendance.FontWeight = If(tabIndex = 1, FontWeights.Bold, FontWeights.SemiBold)

        tabBtnLeave.Background = If(tabIndex = 2, pinkActive, Brushes.Transparent)
        tabBtnLeave.Foreground = If(tabIndex = 2, Brushes.White, normalBrush)
        tabBtnLeave.FontWeight = If(tabIndex = 2, FontWeights.Bold, FontWeights.SemiBold)
    End Sub

    Private Sub tabBtnSchedule_Click(sender As Object, e As RoutedEventArgs) Handles tabBtnSchedule.Click
        SetActiveTab(0)
    End Sub

    Private Sub tabBtnAttendance_Click(sender As Object, e As RoutedEventArgs) Handles tabBtnAttendance.Click
        SetActiveTab(1)
    End Sub

    Private Sub tabBtnLeave_Click(sender As Object, e As RoutedEventArgs) Handles tabBtnLeave.Click
        SetActiveTab(2)
    End Sub

    Public Sub LoadScheduleData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        ' Load Templates
        Try
            _templates = DatabaseHelper.GetAvailableScheduleTemplates()
            cbSchedTemplate.ItemsSource = _templates
            If _templates.Count > 0 Then cbSchedTemplate.SelectedIndex = 0
        Catch ex As Exception
        End Try

        ' Load Assigned Schedules
        Try
            Dim scheds = DatabaseHelper.GetUpcomingSchedules(emp.EmployeeID)
            If scheds IsNot Nothing AndAlso scheds.Count > 0 Then
                icSchedules.ItemsSource = scheds
                lblNoSchedules.Visibility = Visibility.Collapsed
            Else
                icSchedules.ItemsSource = Nothing
                lblNoSchedules.Visibility = Visibility.Visible
            End If
        Catch ex As Exception
            lblNoSchedules.Visibility = Visibility.Visible
        End Try
    End Sub

    Public Sub LoadAttendanceData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            Dim records = DatabaseHelper.GetAttendanceRecords(emp.EmployeeID)
            If records IsNot Nothing AndAlso records.Count > 0 Then
                icFullAttendance.ItemsSource = records
                lblNoFullAttendance.Visibility = Visibility.Collapsed

                Dim onTimeCount As Integer = 0
                Dim otCount As Integer = 0
                Dim utCount As Integer = 0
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
                icFullAttendance.ItemsSource = Nothing
                lblNoFullAttendance.Visibility = Visibility.Visible
                lblCountOnTime.Text = "0"
                lblCountOvertime.Text = "0"
                lblCountUndertime.Text = "0"
                lblTotalAttendanceHours.Text = "0.0 hrs"
            End If
        Catch ex As Exception
            lblNoFullAttendance.Visibility = Visibility.Visible
        End Try
    End Sub

    Public Sub LoadLeaveData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            Dim leaves = DatabaseHelper.GetLeaveRequests(emp.EmployeeID)
            If leaves IsNot Nothing AndAlso leaves.Count > 0 Then
                icLeaveRequests.ItemsSource = leaves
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

        If Not dpSchedDate.SelectedDate.HasValue Then
            MessageBox.Show("Please select a date for the work schedule.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim selectedTemplate = TryCast(cbSchedTemplate.SelectedItem, ScheduleTemplateItem)
        If selectedTemplate Is Nothing Then
            MessageBox.Show("Please select an available shift template.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim targetDate As Date = dpSchedDate.SelectedDate.Value

        Try
            Dim success As Boolean = DatabaseHelper.RegisterSchedule(emp.EmployeeID, targetDate, selectedTemplate.StartTime, selectedTemplate.NoOfHours)
            If success Then
                MessageBox.Show($"Schedule for {targetDate:MMM dd, yyyy} registered successfully!", "Schedule Registered", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadScheduleData()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            Else
                MessageBox.Show("Could not register schedule. Please try again.", "Error", MessageBoxButton.OK, MessageBoxImage.Error)
            End If
        Catch ex As Exception
            MessageBox.Show("Error saving schedule: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub btnSubmitLeave_Click(sender As Object, e As RoutedEventArgs) Handles btnSubmitLeave.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        If Not dpLeaveFrom.SelectedDate.HasValue OrElse Not dpLeaveTo.SelectedDate.HasValue Then
            MessageBox.Show("Please select both start date and end date for the leave request.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim dFrom As Date = dpLeaveFrom.SelectedDate.Value
        Dim dTo As Date = dpLeaveTo.SelectedDate.Value

        If dTo < dFrom Then
            MessageBox.Show("The end date cannot be earlier than the start date.", "Invalid Date Range", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim reason As String = txtLeaveReason.Text.Trim()
        If String.IsNullOrWhiteSpace(reason) Then
            MessageBox.Show("Please provide a reason for your leave request.", "Reason Required", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim selectedTypeItem = TryCast(cbLeaveType.SelectedItem, ComboBoxItem)
        Dim leaveType As String = If(selectedTypeItem IsNot Nothing, selectedTypeItem.Content.ToString(), "Paid")

        Try
            Dim success As Boolean = DatabaseHelper.SubmitLeaveRequest(emp.EmployeeID, leaveType, dFrom, dTo, reason)
            If success Then
                MessageBox.Show($"Your {leaveType} Leave request for {dFrom:MMM dd} - {dTo:MMM dd, yyyy} has been submitted for approval!",
                                "Leave Request Submitted", MessageBoxButton.OK, MessageBoxImage.Information)
                txtLeaveReason.Clear()
                LoadLeaveData()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            Else
                MessageBox.Show("Could not submit leave request. Please try again.", "Submission Error", MessageBoxButton.OK, MessageBoxImage.Error)
            End If
        Catch ex As Exception
            MessageBox.Show("Error submitting leave request: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub
End Class
