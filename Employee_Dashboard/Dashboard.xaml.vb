Public Class Dashboard
    Private ReadOnly _accentBrush As New SolidColorBrush(Color.FromRgb(29, 78, 216))
    Private ReadOnly _accentTintBrush As New SolidColorBrush(Color.FromRgb(239, 246, 255))
    Private ReadOnly _textPrimaryBrush As New SolidColorBrush(Color.FromRgb(51, 65, 85))
    Private ReadOnly _textMutedBrush As New SolidColorBrush(Color.FromRgb(100, 116, 139))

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
            lblEmpRole.Text = $"{UserSession.CurrentEmployee.JobTitle} · {UserSession.CurrentEmployee.DepartmentName}"
            lblStatus.Text = UserSession.CurrentEmployee.Status.ToUpper()

            Select Case UserSession.CurrentEmployee.Status.ToLower()
                Case "active"
                    borderStatus.Background = New SolidColorBrush(Color.FromRgb(236, 253, 245))
                    lblStatus.Foreground = New SolidColorBrush(Color.FromRgb(6, 95, 70))
                Case "on leave"
                    borderStatus.Background = New SolidColorBrush(Color.FromRgb(255, 251, 235))
                    lblStatus.Foreground = New SolidColorBrush(Color.FromRgb(146, 64, 14))
                Case Else
                    borderStatus.Background = New SolidColorBrush(Color.FromRgb(243, 244, 246))
                    lblStatus.Foreground = New SolidColorBrush(Color.FromRgb(55, 65, 81))
            End Select
        Else
            lblEmpName.Text = "User"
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

    Private Sub SetButtonActive(btn As Border, lbl As TextBlock, ico As TextBlock)
        ResetAllNavButtons()
        btn.Background = _accentTintBrush
        btn.BorderBrush = _accentBrush
        lbl.Foreground = _accentBrush
        lbl.FontWeight = FontWeights.SemiBold
        If ico IsNot Nothing Then ico.Foreground = _accentBrush
    End Sub

    Private Sub ResetNavButton(btn As Border, lbl As TextBlock, ico As TextBlock)
        btn.Background = Brushes.Transparent
        btn.BorderBrush = Brushes.Transparent
        lbl.Foreground = _textPrimaryBrush
        lbl.FontWeight = FontWeights.Medium
        If ico IsNot Nothing Then ico.Foreground = _textMutedBrush
    End Sub

    Private Sub ResetAllNavButtons()
        ResetNavButton(btnhome, lblbtnhome, icohome)
        ResetNavButton(btnpay, lblbtnpay, icopay)
        ResetNavButton(btnpayadmin, lblbtnpayadmin, icopayadmin)
        ResetNavButton(btnsched, lblbtnsched, icosched)
        ResetNavButton(btnteam, lblbtnteam, icoteam)
        ResetNavButton(btnaudit, lblbtnaudit, icoaudit)
        ResetNavButton(btnnavprofile, lblbtnprofile, icoprofile)
    End Sub

    Public Sub NavigateToHome()
        SetButtonActive(btnhome, lblbtnhome, icohome)
        lblPageTitle.Text = "Overview"
        Main.Navigate(New Home(Me))
    End Sub

    Public Sub NavigateToPayroll()
        If Not UserSession.HasPermission(Permission.ReadOwnPayroll) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", UserSession.CurrentUserId, "DENIED", "Blocked navigation to Payroll view")
            MessageBox.Show("Access denied: You do not have permission to view payroll data.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnpay, lblbtnpay, icopay)
        lblPageTitle.Text = "My Payroll"
        Main.Navigate(New Payroll())
    End Sub

    Public Sub NavigateToPayrollAdmin()
        If Not UserSession.HasPermission(Permission.ReadAllPayroll) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked navigation to Payroll Admin view")
            MessageBox.Show("Access denied: HR & Payroll role required.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnpayadmin, lblbtnpayadmin, icopayadmin)
        lblPageTitle.Text = "Payroll Management"
        Main.Navigate(New PayrollAdmin())
    End Sub

    Public Sub NavigateToSchedule()
        SetButtonActive(btnsched, lblbtnsched, icosched)
        lblPageTitle.Text = "Schedule & Attendance"
        Main.Navigate(New Schedule(Me))
    End Sub

    Public Sub NavigateToTeamSchedule()
        If Not UserSession.HasPermission(Permission.ReadTeamSchedules) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked navigation to Team Roster view")
            MessageBox.Show("Access denied: Manager role required.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnteam, lblbtnteam, icoteam)
        lblPageTitle.Text = "Team Schedule & Approvals"
        Main.Navigate(New TeamSchedule(Me))
    End Sub

    Public Sub NavigateToAuditLogs()
        If Not UserSession.HasPermission(Permission.ReadAuditLogs) Then
            DatabaseHelper.LogAuditEvent("DENIED_ACCESS", Nothing, "DENIED", "Blocked navigation to Audit Logs view")
            MessageBox.Show("Access denied: IT Admin role required.", "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If
        SetButtonActive(btnaudit, lblbtnaudit, icoaudit)
        lblPageTitle.Text = "Users & Audit Logs"
        Main.Navigate(New AuditLogs())
    End Sub

    Public Sub NavigateToProfile()
        SetButtonActive(btnnavprofile, lblbtnprofile, icoprofile)
        lblPageTitle.Text = "Profile"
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
        lblPageTitle.Text = "Notifications"
        Main.Navigate(New Notification(Me))
    End Sub

    Private Sub btnlogout_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles btnlogout.MouseDown
        Dim result As MessageBoxResult = MessageBox.Show("Sign out of your current session?",
                                                         "Confirm Sign Out", MessageBoxButton.YesNo, MessageBoxImage.Question)
        If result = MessageBoxResult.Yes Then
            UserSession.Clear()
            Dim login As New MainWindow()
            login.Show()
            Me.Close()
        End If
    End Sub
End Class
