Public Class Dashboard

    Private Sub Dashboard_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        If Not UserSession.IsLoggedIn Then
            Dim login As New MainWindow()
            login.Show()
            Me.Close()
            Return
        End If

        ApplyRoleBasedNavigation()
        LoadEmployeeInfo()
        UpdateNotificationBadge()
        NavigateToHome()
    End Sub

    Private Sub ApplyRoleBasedNavigation()
        btnhome.Visibility = If(UserSession.HasPermission(Permission.ClockInOut), Visibility.Visible, Visibility.Collapsed)
        btnpay.Visibility = If(UserSession.HasPermission(Permission.ReadOwnPayroll), Visibility.Visible, Visibility.Collapsed)
        btnpayadmin.Visibility = If(UserSession.HasPermission(Permission.ReadAllPayroll), Visibility.Visible, Visibility.Collapsed)
        btnsched.Visibility = If(UserSession.HasPermission(Permission.ReadOwnSchedule), Visibility.Visible, Visibility.Collapsed)
        btnteam.Visibility = If(UserSession.HasPermission(Permission.ReadTeamSchedules), Visibility.Visible, Visibility.Collapsed)
        btnaudit.Visibility = If(UserSession.HasPermission(Permission.ReadAuditLogs), Visibility.Visible, Visibility.Collapsed)
        btnnavprofile.Visibility = If(UserSession.HasPermission(Permission.ReadOwnProfile), Visibility.Visible, Visibility.Collapsed)
    End Sub

    Public Sub LoadEmployeeInfo()
        If UserSession.CurrentEmployee IsNot Nothing Then
            lblEmpName.Text = UserSession.CurrentEmployee.FullName
            lblEmpRole.Text = $"{UserSession.CurrentEmployee.JobTitle} • {UserSession.CurrentEmployee.DepartmentName}"
            lblStatus.Text = UserSession.CurrentEmployee.Status.ToUpper()

            Select Case UserSession.CurrentEmployee.Status.ToLower()
                Case "active"
                    borderStatus.Background = New SolidColorBrush(Color.FromRgb(16, 185, 129))
                Case "on leave"
                    borderStatus.Background = New SolidColorBrush(Color.FromRgb(245, 158, 11))
                Case Else
                    borderStatus.Background = New SolidColorBrush(Color.FromRgb(107, 114, 128))
            End Select
        Else
            lblEmpName.Text = "Employee"
            lblEmpRole.Text = "Department"
        End If
    End Sub

    Public Sub UpdateNotificationBadge()
        If UserSession.CurrentEmployee IsNot Nothing Then
            Try
                Dim unread As Integer = DatabaseHelper.GetUnreadNotificationCount(UserSession.CurrentEmployee.EmployeeID)
                If unread > 0 Then
                    lblNotifCount.Text = unread.ToString()
                    badgeNotif.Visibility = Visibility.Visible
                Else
                    badgeNotif.Visibility = Visibility.Collapsed
                End If
            Catch ex As Exception
                badgeNotif.Visibility = Visibility.Collapsed
            End Try
        End If
    End Sub

    Private Sub SetButtonActive(btn As Border, lbl As TextBlock, imgDef As Image, imgHov As Image)
        ResetAllNavButtons()
        Dim pinkActive As Color = DirectCast(Application.Current.FindResource("petal_pink"), Color)
        Dim pinkDark As Color = DirectCast(Application.Current.FindResource("BGPink"), Color)

        btn.Background = New SolidColorBrush(pinkActive)
        lbl.Foreground = New SolidColorBrush(pinkDark)
        lbl.FontWeight = FontWeights.Bold

        If imgDef IsNot Nothing Then imgDef.Visibility = Visibility.Collapsed
        If imgHov IsNot Nothing Then imgHov.Visibility = Visibility.Visible
    End Sub

    Private Sub ResetAllNavButtons()
        Dim pinkDark As Color = DirectCast(Application.Current.FindResource("BGPink"), Color)
        Dim whiteColor As Color = Colors.White

        btnhome.Background = New SolidColorBrush(pinkDark)
        lblbtnhome.Foreground = New SolidColorBrush(whiteColor)
        lblbtnhome.FontWeight = FontWeights.SemiBold
        imghome.Visibility = Visibility.Visible
        imghomehover.Visibility = Visibility.Collapsed

        btnpay.Background = New SolidColorBrush(pinkDark)
        lblbtnpay.Foreground = New SolidColorBrush(whiteColor)
        lblbtnpay.FontWeight = FontWeights.SemiBold
        imgpay.Visibility = Visibility.Visible
        imgpayhover.Visibility = Visibility.Collapsed

        btnpayadmin.Background = New SolidColorBrush(pinkDark)
        lblbtnpayadmin.Foreground = New SolidColorBrush(whiteColor)
        lblbtnpayadmin.FontWeight = FontWeights.SemiBold
        imgpayadmin.Visibility = Visibility.Visible
        imgpayadminhover.Visibility = Visibility.Collapsed

        btnsched.Background = New SolidColorBrush(pinkDark)
        lblbtnsched.Foreground = New SolidColorBrush(whiteColor)
        lblbtnsched.FontWeight = FontWeights.SemiBold
        imgsched.Visibility = Visibility.Visible
        imgschedhover.Visibility = Visibility.Collapsed

        btnteam.Background = New SolidColorBrush(pinkDark)
        lblbtnteam.Foreground = New SolidColorBrush(whiteColor)
        lblbtnteam.FontWeight = FontWeights.SemiBold
        imgteam.Visibility = Visibility.Visible
        imgteamhover.Visibility = Visibility.Collapsed

        btnaudit.Background = New SolidColorBrush(pinkDark)
        lblbtnaudit.Foreground = New SolidColorBrush(whiteColor)
        lblbtnaudit.FontWeight = FontWeights.SemiBold

        btnnavprofile.Background = New SolidColorBrush(pinkDark)
        lblbtnprofile.Foreground = New SolidColorBrush(whiteColor)
        lblbtnprofile.FontWeight = FontWeights.SemiBold
    End Sub

    Public Sub NavigateToHome()
        SetButtonActive(btnhome, lblbtnhome, imghome, imghomehover)
        lblPageTitle.Text = "Employee Dashboard"
        Main.Navigate(New Home(Me))
    End Sub

    Public Sub NavigateToPayroll()
        If Not UserSession.HasPermission(Permission.ReadOwnPayroll) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", UserSession.CurrentUserId, "DENIED", "Blocked navigation to Payroll view")
            MessageBox.Show("Access denied: You do not have permission to view payroll data.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnpay, lblbtnpay, imgpay, imgpayhover)
        lblPageTitle.Text = "Payroll & Salary Breakdown"
        Main.Navigate(New Payroll())
    End Sub

    Public Sub NavigateToPayrollAdmin()
        If Not UserSession.HasPermission(Permission.ReadAllPayroll) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked navigation to Payroll Admin view")
            MessageBox.Show("Access denied: HR & Payroll role required.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnpayadmin, lblbtnpayadmin, imgpayadmin, imgpayadminhover)
        lblPageTitle.Text = "Payroll Administration (HR)"
        Main.Navigate(New PayrollAdmin())
    End Sub

    Public Sub NavigateToSchedule()
        SetButtonActive(btnsched, lblbtnsched, imgsched, imgschedhover)
        lblPageTitle.Text = "Work Schedule & Attendance"
        Main.Navigate(New Schedule(Me))
    End Sub

    Public Sub NavigateToTeamSchedule()
        If Not UserSession.HasPermission(Permission.ReadTeamSchedules) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked navigation to Team Roster view")
            MessageBox.Show("Access denied: Manager role required.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnteam, lblbtnteam, imgteam, imgteamhover)
        lblPageTitle.Text = "Department Team Roster & Approvals"
        Main.Navigate(New TeamSchedule(Me))
    End Sub

    Public Sub NavigateToAuditLogs()
        If Not UserSession.HasPermission(Permission.ReadAuditLogs) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked navigation to Audit Logs view")
            MessageBox.Show("Access denied: IT Admin role required.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnaudit, lblbtnaudit, Nothing, Nothing)
        lblPageTitle.Text = "Users & Security Audit Logs"
        Main.Navigate(New AuditLogs())
    End Sub

    Public Sub NavigateToProfile()
        ResetAllNavButtons()
        Dim pinkActive As Color = DirectCast(Application.Current.FindResource("petal_pink"), Color)
        Dim pinkDark As Color = DirectCast(Application.Current.FindResource("BGPink"), Color)
        btnnavprofile.Background = New SolidColorBrush(pinkActive)
        lblbtnprofile.Foreground = New SolidColorBrush(pinkDark)
        lblbtnprofile.FontWeight = FontWeights.Bold

        lblPageTitle.Text = "Personal & Work Profile"
        Main.Navigate(New Profile(Me))
    End Sub

    Private Sub btnhome_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnhome.MouseDown
        NavigateToHome()
    End Sub

    Private Sub btnpay_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnpay.MouseDown
        NavigateToPayroll()
    End Sub

    Private Sub btnpayadmin_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnpayadmin.MouseDown
        NavigateToPayrollAdmin()
    End Sub

    Private Sub btnsched_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnsched.MouseDown
        NavigateToSchedule()
    End Sub

    Private Sub btnteam_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnteam.MouseDown
        NavigateToTeamSchedule()
    End Sub

    Private Sub btnaudit_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnaudit.MouseDown
        NavigateToAuditLogs()
    End Sub

    Private Sub btnnavprofile_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnnavprofile.MouseDown
        NavigateToProfile()
    End Sub

    Private Sub btnprofile_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnprofile.MouseDown
        NavigateToProfile()
    End Sub

    Private Sub btnnotif_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnnotif.MouseDown
        ResetAllNavButtons()
        lblPageTitle.Text = "Notifications & Alerts"
        Main.Navigate(New Notification(Me))
    End Sub

    Private Sub btnlogout_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnlogout.MouseDown
        Dim result As MessageBoxResult = MessageBox.Show("Are you sure you want to log out of your session?",
                                                         "Confirm Logout", MessageBoxButton.YesNo, MessageBoxImage.Question)
        If result = MessageBoxResult.Yes Then
            UserSession.Clear()
            Dim login As New MainWindow()
            login.Show()
            Me.Close()
        End If
    End Sub
End Class
