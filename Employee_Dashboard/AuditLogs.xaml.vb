Public Class AuditLogs
    Private Sub AuditLogs_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        LoadUsers()
        LoadLogs()
    End Sub

    Private Sub LoadUsers()
        Try
            Dim users = DatabaseHelper.GetAllUserRoles()
            dgUsers.ItemsSource = users
            cbTargetUser.ItemsSource = users
            If users.Count > 0 Then cbTargetUser.SelectedIndex = 0
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error loading users: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub LoadLogs()
        Dim selectedItem = TryCast(cbOutcomeFilter.SelectedItem, ComboBoxItem)
        Dim outcomeFilter As String = If(selectedItem IsNot Nothing, selectedItem.Content.ToString(), "ALL")

        Try
            dgAuditLogs.ItemsSource = DatabaseHelper.GetAuditLogs(200, outcomeFilter)
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error loading audit logs: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub cbOutcomeFilter_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbOutcomeFilter.SelectionChanged
        If IsLoaded Then LoadLogs()
    End Sub

    Private Sub btnRefreshAudit_Click(sender As Object, e As RoutedEventArgs) Handles btnRefreshAudit.Click
        LoadUsers()
        LoadLogs()
    End Sub

    Private Sub btnUpdateRole_Click(sender As Object, e As RoutedEventArgs) Handles btnUpdateRole.Click
        Dim selectedUser = TryCast(cbTargetUser.SelectedItem, UserRoleRecord)
        Dim selectedRoleItem = TryCast(cbNewRole.SelectedItem, ComboBoxItem)
        If selectedUser Is Nothing OrElse selectedRoleItem Is Nothing Then Return

        Dim newRole As UserRole = UserSession.ParseRole(selectedRoleItem.Content.ToString())
        Try
            If DatabaseHelper.UpdateUserRole(selectedUser.EmployeeID, newRole) Then
                MessageBox.Show($"Updated role for {selectedUser.Username} to {selectedRoleItem.Content}.", "Role Updated", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadUsers()
                LoadLogs()
            End If
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error updating role: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub
End Class
