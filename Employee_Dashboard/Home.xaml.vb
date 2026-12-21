Imports System.Windows.Threading

Public Class Home
    Private ReadOnly _parentDash As Dashboard
    Private _clockTimer As DispatcherTimer

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Sub New(parentDashboard As Dashboard)
        InitializeComponent()
        _parentDash = parentDashboard
    End Sub

    Private Sub Home_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        ' Start live clock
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
    End Sub

    Public Sub RefreshDashboardData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        lblGreetingName.Text = emp.FirstName
        lblStatBaseSalary.Text = If(UserSession.HasPermission(Permission.ReadOwnPayroll) OrElse UserSession.HasPermission(Permission.ReadAllPayroll), $"₱{emp.BaseSalary:N2}", "Restricted")
        lblStatJobTitle.Text = emp.JobTitle
        lblStatJobLevel.Text = $"{emp.EmployeeLevel} Shift"

        ' 1. Check Today's Clock In/Out Status
        UpdateAttendanceClockState(emp.EmployeeID)

        ' 2. Load Performance
        Try
            Dim perf = DatabaseHelper.GetPerformance(emp.EmployeeID)
            lblStatRating.Text = $"★ {perf.Rating}.0 / 5"
        Catch ex As Exception
            lblStatRating.Text = "★ 5.0 / 5"
        End Try

        ' 3. Load Attendance Records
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

        ' 4. Load Upcoming Schedules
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
                lblStatNextShift.Text = "08:00 AM"
                lblStatShiftHours.Text = "Standard 8-hour shift"
            End If
        Catch ex As Exception
            lblNoHomeSchedules.Visibility = Visibility.Visible
        End Try

        ' 5. Load Recent Notifications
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

    Private Sub UpdateAttendanceClockState(employeeId As Integer)
        Try
            Dim todayAtt = DatabaseHelper.GetTodayAttendance(employeeId)
            If todayAtt Is Nothing Then
                ' Not clocked in yet
                lblClockStatus.Text = "Status: Not Clocked In Today"
                lblClockStatus.Foreground = New SolidColorBrush(Color.FromRgb(107, 114, 128))
                btnClockAction.Content = "⏱ Time In (Clock In)"
                btnClockAction.Background = New SolidColorBrush(Color.FromRgb(16, 185, 129)) ' Green
                btnClockAction.IsEnabled = True
            ElseIf todayAtt.TimeIn.HasValue AndAlso (Not todayAtt.TimeOut.HasValue OrElse todayAtt.TimeOut.Value.TotalSeconds = 0) Then
                ' Clocked in, ready to clock out
                lblClockStatus.Text = $"Status: Clocked In at {todayAtt.TimeInDisplay}"
                lblClockStatus.Foreground = New SolidColorBrush(Color.FromRgb(16, 185, 129))
                btnClockAction.Content = "⏹ Time Out (Clock Out)"
                btnClockAction.Background = New SolidColorBrush(Color.FromRgb(245, 158, 11)) ' Amber
                btnClockAction.IsEnabled = True
            Else
                ' Already completed today's shift
                lblClockStatus.Text = $"Shift Completed: {todayAtt.TimeInDisplay} - {todayAtt.TimeOutDisplay}"
                lblClockStatus.Foreground = New SolidColorBrush(Color.FromRgb(59, 130, 246))
                btnClockAction.Content = "✔ Shift Logged For Today"
                btnClockAction.Background = New SolidColorBrush(Color.FromRgb(156, 163, 175))
                btnClockAction.IsEnabled = False
            End If
        Catch ex As Exception
            lblClockStatus.Text = "Attendance Status: Ready"
        End Try
    End Sub

    Private Sub btnClockAction_Click(sender As Object, e As RoutedEventArgs) Handles btnClockAction.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Dim todayAtt = DatabaseHelper.GetTodayAttendance(emp.EmployeeID)
        If todayAtt Is Nothing Then
            ' Clock in
            If DatabaseHelper.ClockIn(emp.EmployeeID) Then
                MessageBox.Show($"Daily Time-In recorded successfully at {DateTime.Now:hh:mm tt}!",
                                "Clock In Success", MessageBoxButton.OK, MessageBoxImage.Information)
                RefreshDashboardData()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            Else
                MessageBox.Show("Could not record clock in. Please check connection.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning)
            End If
        ElseIf todayAtt.TimeIn.HasValue AndAlso (Not todayAtt.TimeOut.HasValue OrElse todayAtt.TimeOut.Value.TotalSeconds = 0) Then
            ' Clock out
            If DatabaseHelper.ClockOut(emp.EmployeeID) Then
                MessageBox.Show($"Daily Time-Out recorded successfully at {DateTime.Now:hh:mm tt}!",
                                "Clock Out Success", MessageBoxButton.OK, MessageBoxImage.Information)
                RefreshDashboardData()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            Else
                MessageBox.Show("Could not record clock out. Please check connection.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning)
            End If
        End If
    End Sub

    Private Sub btnViewAllAttendance_Click(sender As Object, e As RoutedEventArgs) Handles btnViewAllAttendance.Click
        If _parentDash IsNot Nothing Then
            _parentDash.NavigateToSchedule()
        End If
    End Sub

    Private Sub btnViewSchedule_Click(sender As Object, e As RoutedEventArgs) Handles btnViewSchedule.Click
        If _parentDash IsNot Nothing Then
            _parentDash.NavigateToSchedule()
        End If
    End Sub

    Private Sub btnViewNotifs_Click(sender As Object, e As RoutedEventArgs) Handles btnViewNotifs.Click
        If _parentDash IsNot Nothing Then
            _parentDash.Main.Navigate(New Notification(_parentDash))
        End If
    End Sub
End Class
