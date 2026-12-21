Public Class AuditLogs
    Private Sub AuditLogs_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        LoadLookups()
        LoadUsers()
        LoadAccountRequests()
        LoadLogs()
    End Sub

    Private Sub LoadLookups()
        Try
            Dim depts = DatabaseHelper.GetDepartments()
            cbNewDept.ItemsSource = depts
            cbOnboardDept.ItemsSource = depts
            If depts.Count > 0 Then
                cbNewDept.SelectedIndex = 0
                cbOnboardDept.SelectedIndex = 0
            End If

            Dim jobs = DatabaseHelper.GetJobPositions()
            cbOnboardJob.ItemsSource = jobs
            If jobs.Count > 0 Then cbOnboardJob.SelectedIndex = 0
        Catch ex As Exception
        End Try
    End Sub

    Private Sub LoadUsers()
        Try
            Dim users = DatabaseHelper.GetAllUserRoles()
            dgUsers.ItemsSource = users
            cbTargetUser.ItemsSource = users
            If users.Count > 0 AndAlso cbTargetUser.SelectedIndex < 0 Then cbTargetUser.SelectedIndex = 0
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error loading users: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub LoadAccountRequests()
        Try
            dgAccountRequests.ItemsSource = DatabaseHelper.GetAccountRequests()
        Catch ex As Exception
        End Try
    End Sub

    Private Sub LoadLogs()
        Dim selectedItem = TryCast(cbOutcomeFilter.SelectedItem, ComboBoxItem)
        Dim outcomeFilter As String = If(selectedItem IsNot Nothing, selectedItem.Content.ToString(), "ALL")
        Dim query As String = If(txtAuditSearch IsNot Nothing, txtAuditSearch.Text.Trim(), "")

        Try
            dgAuditLogs.ItemsSource = DatabaseHelper.GetAuditLogs(200, outcomeFilter, query)
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error loading audit logs: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub cbOutcomeFilter_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbOutcomeFilter.SelectionChanged
        If IsLoaded Then LoadLogs()
    End Sub

    Private Sub txtAuditSearch_TextChanged(sender As Object, e As TextChangedEventArgs) Handles txtAuditSearch.TextChanged
        If IsLoaded Then LoadLogs()
    End Sub

    Private Sub btnRefreshAudit_Click(sender As Object, e As RoutedEventArgs) Handles btnRefreshAudit.Click
        LoadUsers()
        LoadAccountRequests()
        LoadLogs()
    End Sub

    Private Sub cbTargetUser_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbTargetUser.SelectionChanged
        Dim u = TryCast(cbTargetUser.SelectedItem, UserRoleRecord)
        If u Is Nothing Then Return

        For i As Integer = 0 To cbNewRole.Items.Count - 1
            Dim item = TryCast(cbNewRole.Items(i), ComboBoxItem)
            If item IsNot Nothing AndAlso String.Equals(item.Content.ToString(), u.RoleDisplay, StringComparison.OrdinalIgnoreCase) Then
                cbNewRole.SelectedIndex = i : Exit For
            End If
        Next
        For i As Integer = 0 To cbNewDept.Items.Count - 1
            Dim d = TryCast(cbNewDept.Items(i), DepartmentOption)
            If d IsNot Nothing AndAlso d.DepartmentID = u.DepartmentID Then
                cbNewDept.SelectedIndex = i : Exit For
            End If
        Next
    End Sub

    Private Sub btnUpdateRole_Click(sender As Object, e As RoutedEventArgs) Handles btnUpdateRole.Click
        Dim selectedUser = TryCast(cbTargetUser.SelectedItem, UserRoleRecord)
        Dim selectedRoleItem = TryCast(cbNewRole.SelectedItem, ComboBoxItem)
        Dim selectedDept = TryCast(cbNewDept.SelectedItem, DepartmentOption)
        If selectedUser Is Nothing OrElse selectedRoleItem Is Nothing Then Return

        Dim newRole As UserRole = UserSession.ParseRole(selectedRoleItem.Content.ToString())
        Try
            Dim changed As Boolean = False
            If newRole <> selectedUser.CurrentRole Then changed = DatabaseHelper.UpdateUserRole(selectedUser.EmployeeID, newRole) OrElse changed
            If selectedDept IsNot Nothing AndAlso selectedDept.DepartmentID <> selectedUser.DepartmentID Then
                changed = DatabaseHelper.UpdateUserDepartment(selectedUser.EmployeeID, selectedDept.DepartmentID) OrElse changed
            End If
            If changed Then
                MessageBox.Show($"Updated account {selectedUser.Username}.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadUsers() : LoadLogs()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub

    Private Sub btnApproveReq_Click(sender As Object, e As RoutedEventArgs) Handles btnApproveReq.Click
        Dim req = TryCast(dgAccountRequests.SelectedItem, AccountRequestItem)
        Dim dept = TryCast(cbOnboardDept.SelectedItem, DepartmentOption)
        Dim job = TryCast(cbOnboardJob.SelectedItem, JobPositionOption)
        Dim lvlItem = TryCast(cbOnboardLevel.SelectedItem, ComboBoxItem)
        Dim roleItem = TryCast(cbOnboardRole.SelectedItem, ComboBoxItem)
        If req Is Nothing OrElse dept Is Nothing OrElse job Is Nothing OrElse lvlItem Is Nothing OrElse roleItem Is Nothing Then
            MessageBox.Show("Select a pending request and onboarding options.", "Selection Required", MessageBoxButton.OK, MessageBoxImage.Information)
            Return
        End If

        Try
            Dim role As UserRole = UserSession.ParseRole(roleItem.Content.ToString())
            If DatabaseHelper.ApproveAccountRequest(req.RequestID, dept.DepartmentID, job.JobRoleID, lvlItem.Content.ToString(), role) Then
                MessageBox.Show($"Approved and onboarded {req.FullName} ({req.Username}).", "Onboarded", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadUsers() : LoadAccountRequests() : LoadLogs()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Onboarding Error", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub

    Private Sub btnRejectReq_Click(sender As Object, e As RoutedEventArgs) Handles btnRejectReq.Click
        Dim req = TryCast(dgAccountRequests.SelectedItem, AccountRequestItem)
        If req Is Nothing Then Return
        Try
            If DatabaseHelper.RejectAccountRequest(req.RequestID) Then
                LoadAccountRequests() : LoadLogs()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Warning)
        End Try
    End Sub
End Class
