Public Class PayrollAdmin
    Private _selectedRow As PayrollAdminRow

    Private Sub PayrollAdmin_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        LoadPayrollList()
    End Sub

    Private Sub LoadPayrollList()
        Try
            dgPayrollAdmin.ItemsSource = DatabaseHelper.GetPayrollAdminList()
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error loading payroll records: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub dgPayrollAdmin_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles dgPayrollAdmin.SelectionChanged
        _selectedRow = TryCast(dgPayrollAdmin.SelectedItem, PayrollAdminRow)
        If _selectedRow Is Nothing Then Return

        lblSelectedPayrollEmp.Text = $"Editing Compensation: #{_selectedRow.EmployeeID} - {_selectedRow.FullName} ({_selectedRow.JobTitle})"
        txtBaseSalary.Text = _selectedRow.BaseSalary.ToString("F2")
        txtSSS.Text = _selectedRow.SSS.ToString("F2")
        txtPhilHealth.Text = _selectedRow.PhilHealth.ToString("F2")
        txtPagIbig.Text = _selectedRow.PagIbig.ToString("F2")
    End Sub

    Private Sub btnRefreshPayroll_Click(sender As Object, e As RoutedEventArgs) Handles btnRefreshPayroll.Click
        LoadPayrollList()
    End Sub

    Private Sub btnSavePayroll_Click(sender As Object, e As RoutedEventArgs) Handles btnSavePayroll.Click
        If _selectedRow Is Nothing Then
            MessageBox.Show("Please select an employee row from the table first.", "Selection Required", MessageBoxButton.OK, MessageBoxImage.Information)
            Return
        End If

        Dim baseSal As Double
        Dim sss As Double
        Dim philHealth As Double
        Dim pagIbig As Double

        If Not Double.TryParse(txtBaseSalary.Text, baseSal) OrElse
           Not Double.TryParse(txtSSS.Text, sss) OrElse
           Not Double.TryParse(txtPhilHealth.Text, philHealth) OrElse
           Not Double.TryParse(txtPagIbig.Text, pagIbig) Then
            MessageBox.Show("Please enter valid numeric amounts for salary and deductions.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Try
            If DatabaseHelper.UpdateEmployeePayroll(_selectedRow.EmployeeID, _selectedRow.JobRoleID, baseSal, sss, philHealth, pagIbig) Then
                MessageBox.Show($"Updated compensation record for {_selectedRow.FullName}.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadPayrollList()
            End If
        Catch ex As UnauthorizedAccessException
            MessageBox.Show(ex.Message, "Access Denied", MessageBoxButton.OK, MessageBoxImage.Warning)
        Catch ex As Exception
            MessageBox.Show("Error saving payroll update: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub
End Class
