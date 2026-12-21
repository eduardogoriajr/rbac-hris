Imports System.Windows.Threading

Public Class Home
    Private ReadOnly _parentDash As Dashboard
    Private _clockTimer As DispatcherTimer
    Private _activeTimeIn As TimeSpan? = Nothing
    Private _salaryVisible As Boolean = False

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Sub New(parentDashboard As Dashboard)
        InitializeComponent()
        _parentDash = parentDashboard
    End Sub

    Private Sub Home_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        _clockTimer = New DispatcherTimer()
        _clockTimer.Interval = TimeSpan.FromSeconds(1)
        AddHandler _clockTimer.Tick, AddressOf UpdateClock
        _clockTimer.Start()
        UpdateClock(Nothing, Nothing)

        lblCurrentDate.Text = DateTime.Now.ToString("dddd, MMMM dd, yyyy")
        RefreshDashboardData()
    End Sub

    Private Sub UpdateClock(sender As Object, e As EventArgs)
        lblLiveClock.Text = DateTime.Now.ToString("hh:mm:ss tt")
        If _activeTimeIn.HasValue Then
            Dim elapsed As TimeSpan = DateTime.Now.TimeOfDay - _activeTimeIn.Value
            If elapsed.TotalSeconds < 0 Then elapsed = TimeSpan.Zero
            lblElapsed.Text = $"Elapsed: {elapsed:hh\:mm\:ss}"
        End If
    End Sub

    Public Sub RefreshDashboardData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        lblGreetingName.Text = emp.FullName
        lblStatJobTitle.Text = emp.JobTitle
        lblStatJobLevel.Text = $"{emp.EmployeeLevel} schedule"

        UpdateSalaryDisplay(emp)
        UpdateAttendanceClockState(emp.EmployeeID)

        Try
            Dim perf = DatabaseHelper.GetPerformance(emp.EmployeeID)
            lblStatRating.Text = $"{perf.Rating}.0 / 5"
        Catch ex As Exception
            lblStatRating.Text = "-- / 5"
        End Try

        Try
            Dim records = DatabaseHelper.GetAttendanceRecords(emp.EmployeeID)
            If records IsNot Nothing AndAlso records.Count > 0 Then
                icRecentAttendance.ItemsSource = records.Take(5).ToList()
                lblNoAttendance.Visibility = Visibility.Collapsed

                Dim totalHrs As Double = 0.0
                For Each r In records
                    totalHrs += r.HoursWorked
                Next
                lblStatHours.Text = $"{totalHrs:F1} hrs"
            Else
                icRecentAttendance.ItemsSource = Nothing
                lblNoAttendance.Visibility = Visibility.Visible
                lblStatHours.Text = "0.0 hrs"
            End If
        Catch ex As Exception
            lblNoAttendance.Visibility = Visibility.Visible
        End Try

        Try
            Dim scheds = DatabaseHelper.GetUpcomingSchedules(emp.EmployeeID)
            If scheds IsNot Nothing AndAlso scheds.Count > 0 Then
                icHomeSchedules.ItemsSource = scheds.Take(3).ToList()
                lblNoHomeSchedules.Visibility = Visibility.Collapsed

                Dim firstSched = scheds.First()
                lblStatNextShift.Text = DateTime.Today.Add(firstSched.SchedTime).ToString("hh:mm tt")
                lblStatShiftHours.Text = $"{firstSched.NoOfHours} hours scheduled"
            Else
                icHomeSchedules.ItemsSource = Nothing
                lblNoHomeSchedules.Visibility = Visibility.Visible
                lblStatNextShift.Text = "--:--"
                lblStatShiftHours.Text = "No shift scheduled"
            End If
        Catch ex As Exception
            lblNoHomeSchedules.Visibility = Visibility.Visible
        End Try

        Try
            Dim notifs = DatabaseHelper.GetNotifications(emp.EmployeeID)
            If notifs IsNot Nothing AndAlso notifs.Count > 0 Then
                icHomeNotifs.ItemsSource = notifs.Take(3).ToList()
                lblNoHomeNotifs.Visibility = Visibility.Collapsed
            Else
                icHomeNotifs.ItemsSource = Nothing
                lblNoHomeNotifs.Visibility = Visibility.Visible
            End If
        Catch ex As Exception
            lblNoHomeNotifs.Visibility = Visibility.Visible
        End Try
    End Sub

    Private Sub UpdateSalaryDisplay(emp As Employee)
        Dim canViewOwn As Boolean = UserSession.HasPermission(Permission.ReadOwnPayroll) OrElse UserSession.HasPermission(Permission.ReadAllPayroll)
        If Not canViewOwn Then
            lblStatBaseSalary.Text = "Restricted"
            btnToggleSalary.Visibility = Visibility.Collapsed
            _salaryVisible = False
            Return
        End If

        btnToggleSalary.Visibility = Visibility.Visible
        If _salaryVisible Then
            lblStatBaseSalary.Text = $"₱{emp.BaseSalary:N2}"
            btnToggleSalary.Content = "Hide"
        Else
            lblStatBaseSalary.Text = "₱••,•••.••"
            btnToggleSalary.Content = "Show"
        End If
    End Sub

    Private Sub btnToggleSalary_Click(sender As Object, e As RoutedEventArgs) Handles btnToggleSalary.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        If Not UserSession.HasPermission(Permission.ReadOwnPayroll) AndAlso Not UserSession.HasPermission(Permission.ReadAllPayroll) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", emp.EmployeeID, "DENIED", "Blocked salary reveal toggle on Overview")
            Return
        End If

        _salaryVisible = Not _salaryVisible
        If _salaryVisible Then
            DatabaseHelper.LogAuditEvent("VIEW_SALARY", emp.EmployeeID, "ALLOWED", $"Revealed own base salary summary on Overview (employee #{emp.EmployeeID})")
        End If
        UpdateSalaryDisplay(emp)
    End Sub

    Private Sub UpdateAttendanceClockState(employeeId As Integer)
        _activeTimeIn = Nothing
        Try
            Dim todayAtt = DatabaseHelper.GetTodayAttendance(employeeId)
            If todayAtt Is Nothing Then
                lblClockStatus.Text = "Not Clocked In"
                lblClockStatus.Foreground = New SolidColorBrush(Color.FromRgb(55, 65, 81))
                badgeClockState.Background = New SolidColorBrush(Color.FromRgb(243, 244, 246))
                lblElapsed.Text = "Elapsed: 00:00:00"
                btnClockAction.Content = "Clock In"
                btnClockAction.IsEnabled = True
            ElseIf todayAtt.TimeIn.HasValue AndAlso (Not todayAtt.TimeOut.HasValue OrElse todayAtt.TimeOut.Value.TotalSeconds = 0) Then
                _activeTimeIn = todayAtt.TimeIn
                lblClockStatus.Text = $"Clocked In at {todayAtt.TimeInDisplay}"
                lblClockStatus.Foreground = New SolidColorBrush(Color.FromRgb(6, 95, 70))
                badgeClockState.Background = New SolidColorBrush(Color.FromRgb(236, 253, 245))
                UpdateClock(Nothing, Nothing)
                btnClockAction.Content = "Clock Out"
                btnClockAction.IsEnabled = True
            Else
                lblClockStatus.Text = "Completed"
                lblClockStatus.Foreground = New SolidColorBrush(Color.FromRgb(55, 65, 81))
                badgeClockState.Background = New SolidColorBrush(Color.FromRgb(243, 244, 246))
                lblElapsed.Text = $"Shift: {todayAtt.TimeInDisplay} - {todayAtt.TimeOutDisplay} ({todayAtt.HoursDisplay})"
                btnClockAction.Content = "Completed"
                btnClockAction.IsEnabled = False
            End If
        Catch ex As Exception
            lblClockStatus.Text = "Unavailable"
        End Try
    End Sub

    Private Sub btnClockAction_Click(sender As Object, e As RoutedEventArgs) Handles btnClockAction.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Dim todayAtt = DatabaseHelper.GetTodayAttendance(emp.EmployeeID)
        If todayAtt Is Nothing Then
            If DatabaseHelper.ClockIn(emp.EmployeeID) Then
                RefreshDashboardData()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            Else
                MessageBox.Show("You have already clocked in today.", "Clock In", MessageBoxButton.OK, MessageBoxImage.Information)
            End If
        ElseIf todayAtt.TimeIn.HasValue AndAlso (Not todayAtt.TimeOut.HasValue OrElse todayAtt.TimeOut.Value.TotalSeconds = 0) Then
            If DatabaseHelper.ClockOut(emp.EmployeeID) Then
                RefreshDashboardData()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            Else
                MessageBox.Show("Could not record clock out.", "Clock Out", MessageBoxButton.OK, MessageBoxImage.Warning)
            End If
        End If
    End Sub

    Private Sub btnViewAllAttendance_Click(sender As Object, e As RoutedEventArgs) Handles btnViewAllAttendance.Click
        If _parentDash IsNot Nothing Then _parentDash.NavigateToSchedule()
    End Sub

    Private Sub btnViewSchedule_Click(sender As Object, e As RoutedEventArgs) Handles btnViewSchedule.Click
        If _parentDash IsNot Nothing Then _parentDash.NavigateToSchedule()
    End Sub

    Private Sub btnViewNotifs_Click(sender As Object, e As RoutedEventArgs) Handles btnViewNotifs.Click
        If _parentDash IsNot Nothing Then _parentDash.Main.Navigate(New Notification(_parentDash))
    End Sub
End Class
