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
            lblDeptScope.Text = $"Scoped strictly to {UserSession.CurrentEmployee.DepartmentName} (Department #{UserSession.CurrentDepartmentId}). Zero salary data exposed."
        End If
        LoadTeamData()
    End Sub

    Private Sub LoadTeamData()
        Dim deptId As Integer = UserSession.CurrentDepartmentId
        Try
            Dim members = DatabaseHelper.GetDepartmentEmployees(deptId)
            dgTeamMembers.ItemsSource = members
            cbTeamMember.ItemsSource = members
            If members.Count > 0 Then cbTeamMember.SelectedIndex = 0

            Dim templates = DatabaseHelper.GetAvailableScheduleTemplates()
            cbShiftTemplate.ItemsSource = templates
            If templates.Count > 0 Then cbShiftTemplate.SelectedIndex = 0

            dgTeamLeaves.ItemsSource = DatabaseHelper.GetTeamLeaveRequests(deptId)
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error loading team roster: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub btnAssignShift_Click(sender As Object, e As RoutedEventArgs) Handles btnAssignShift.Click
        Dim member = TryCast(cbTeamMember.SelectedItem, TeamMemberRow)
        Dim tmpl = TryCast(cbShiftTemplate.SelectedItem, ScheduleTemplateItem)
        If member Is Nothing OrElse tmpl Is Nothing OrElse Not dpShiftDate.SelectedDate.HasValue Then
            MessageBox.Show("Please select a team member, date, and shift template.", "Validation Warning", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Try
            If DatabaseHelper.AssignShift(member.EmployeeID, dpShiftDate.SelectedDate.Value, tmpl.StartTime, tmpl.NoOfHours) Then
                MessageBox.Show($"Assigned {tmpl.Label} to {member.FullName} on {dpShiftDate.SelectedDate.Value:MMM dd, yyyy}.",
                                "Shift Assigned", MessageBoxButton.OK, MessageBoxImage.Information)
                If _parentDash IsNot Nothing Then _parentDash.UpdateNotificationBadge()
            End If
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error assigning shift: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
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
        If leaveRow Is Nothing Then
            MessageBox.Show("Please select a leave request first.", "Selection Required", MessageBoxButton.OK, MessageBoxImage.Information)
            Return
        End If

        Try
            If DatabaseHelper.DecideLeaveRequest(leaveRow.LeaveID, approve) Then
                MessageBox.Show($"Leave request #{leaveRow.LeaveID} marked as {If(approve, "Approved", "Rejected")}.",
                                "Decision Saved", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadTeamData()
            End If
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error updating leave request: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub
End Class
