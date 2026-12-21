Public Class TeamSchedule
    Private ReadOnly _parentDash As Dashboard

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Sub New(parentDashboard As Dashboard)
        InitializeComponent()
        _parentDash = parentDashboard
    End Sub

    Private Sub TeamSchedule_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        dpShiftDate.SelectedDate = DateTime.Today.AddDays(1)
        If UserSession.CurrentEmployee IsNot Nothing Then
            lblDeptScope.Text = $"{UserSession.CurrentEmployee.DepartmentName} (Department #{UserSession.CurrentDepartmentId}) · Roster, shifts, leaves, corrections, and evaluations"
        End If
        LoadTeamData()
    End Sub

    Private Sub LoadTeamData()
        Dim deptId As Integer = UserSession.CurrentDepartmentId
        Try
            Dim members = DatabaseHelper.GetDepartmentEmployees(deptId)
            dgTeamMembers.ItemsSource = members
            cbTeamMember.ItemsSource = members
            cbEvalEmployee.ItemsSource = members
            If members.Count > 0 AndAlso cbTeamMember.SelectedIndex < 0 Then cbTeamMember.SelectedIndex = 0
            If members.Count > 0 AndAlso cbEvalEmployee.SelectedIndex < 0 Then cbEvalEmployee.SelectedIndex = 0

            Dim templates = DatabaseHelper.GetAvailableScheduleTemplates()
            cbShiftTemplate.ItemsSource = templates
            If templates.Count > 0 AndAlso cbShiftTemplate.SelectedIndex < 0 Then cbShiftTemplate.SelectedIndex = 0

            dgTeamShifts.ItemsSource = DatabaseHelper.GetTeamSchedules(deptId)
            dgTeamLeaves.ItemsSource = DatabaseHelper.GetTeamLeaveRequests(deptId)
            dgCorrections.ItemsSource = DatabaseHelper.GetTeamAttendanceCorrections(deptId)
            CheckDoubleBooking()
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error loading team roster: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub cbTeamMember_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbTeamMember.SelectionChanged
        CheckDoubleBooking()
    End Sub

    Private Sub dpShiftDate_SelectedDateChanged(sender As Object, e As SelectionChangedEventArgs) Handles dpShiftDate.SelectedDateChanged
        CheckDoubleBooking()
    End Sub

    Private Sub CheckDoubleBooking()
        Dim member = TryCast(cbTeamMember.SelectedItem, TeamMemberRow)
        If member Is Nothing OrElse Not dpShiftDate.SelectedDate.HasValue Then
            lblDoubleBookWarning.Visibility = Visibility.Collapsed
            Return
        End If

        Try
            If DatabaseHelper.HasApprovedLeaveOnDate(member.EmployeeID, dpShiftDate.SelectedDate.Value) Then
                lblDoubleBookWarning.Text = $"Blocked: {member.FullName} has an approved leave on {dpShiftDate.SelectedDate.Value:MMM dd, yyyy}."
                lblDoubleBookWarning.Visibility = Visibility.Visible
            ElseIf DatabaseHelper.ScheduleExists(member.EmployeeID, dpShiftDate.SelectedDate.Value) Then
                lblDoubleBookWarning.Text = $"Notice: {member.FullName} already has a shift on {dpShiftDate.SelectedDate.Value:MMM dd, yyyy}. Saving will update it."
                lblDoubleBookWarning.Visibility = Visibility.Visible
            Else
                lblDoubleBookWarning.Visibility = Visibility.Collapsed
            End If
        Catch ex As Exception
            lblDoubleBookWarning.Visibility = Visibility.Collapsed
        End Try
    End Sub

    Private Sub btnAssignShift_Click(sender As Object, e As RoutedEventArgs) Handles btnAssignShift.Click
        Dim member = TryCast(cbTeamMember.SelectedItem, TeamMemberRow)
        Dim tmpl = TryCast(cbShiftTemplate.SelectedItem, ScheduleTemplateItem)
        If member Is Nothing OrElse tmpl Is Nothing OrElse Not dpShiftDate.SelectedDate.HasValue Then Return

        Dim targetDate As Date = dpShiftDate.SelectedDate.Value
        If DatabaseHelper.ScheduleExists(member.EmployeeID, targetDate) Then
            Dim overwrite = MessageBox.Show($"{member.FullName} already has a shift on {targetDate:MMM dd, yyyy}. Replace it?",
                                            "Confirm Update", MessageBoxButton.YesNo, MessageBoxImage.Question)
            If overwrite <> MessageBoxResult.Yes Then Return
        End If

        Try
            If DatabaseHelper.AssignShift(member.EmployeeID, targetDate, tmpl.StartTime, tmpl.NoOfHours) Then
                MessageBox.Show($"Assigned {tmpl.Label} to {member.FullName}.", "Shift Saved", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadTeamData()
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Shift Blocked", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub

    Private Sub btnApproveLeave_Click(sender As Object, e As RoutedEventArgs) Handles btnApproveLeave.Click
        HandleLeaveDecision(True)
    End Sub

    Private Sub btnRejectLeave_Click(sender As Object, e As RoutedEventArgs) Handles btnRejectLeave.Click
        HandleLeaveDecision(False)
    End Sub

    Private Sub HandleLeaveDecision(approve As Boolean)
        Dim leaveRow = TryCast(dgTeamLeaves.SelectedItem, TeamLeaveRequestRow)
        If leaveRow Is Nothing Then Return
        Try
            If DatabaseHelper.DecideLeaveRequest(leaveRow.LeaveID, approve) Then LoadTeamData()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub

    Private Sub btnApproveCorr_Click(sender As Object, e As RoutedEventArgs) Handles btnApproveCorr.Click
        HandleCorrectionDecision(True)
    End Sub

    Private Sub btnRejectCorr_Click(sender As Object, e As RoutedEventArgs) Handles btnRejectCorr.Click
        HandleCorrectionDecision(False)
    End Sub

    Private Sub HandleCorrectionDecision(approve As Boolean)
        Dim row = TryCast(dgCorrections.SelectedItem, AttendanceCorrectionRow)
        If row Is Nothing Then Return
        Try
            If DatabaseHelper.DecideAttendanceCorrection(row.CorrectionID, approve) Then LoadTeamData()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub

    Private Sub btnSaveEvaluation_Click(sender As Object, e As RoutedEventArgs) Handles btnSaveEvaluation.Click
        Dim member = TryCast(cbEvalEmployee.SelectedItem, TeamMemberRow)
        Dim ratingItem = TryCast(cbEvalRating.SelectedItem, ComboBoxItem)
        If member Is Nothing OrElse ratingItem Is Nothing Then Return

        Dim review As String = txtEvalReview.Text.Trim()
        If String.IsNullOrWhiteSpace(review) Then
            MessageBox.Show("Enter feedback notes for the evaluation.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Try
            Dim rating As Integer = Convert.ToInt32(ratingItem.Content.ToString())
            If DatabaseHelper.AddPerformanceReview(member.EmployeeID, rating, review) Then
                MessageBox.Show($"Saved {rating}/5 evaluation for {member.FullName}.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information)
                txtEvalReview.Clear()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub
End Class
