Public Class PayrollAdmin
    Private _selectedRow As PayrollAdminRow
    Private _suppressPreview As Boolean = False

    Private Sub PayrollAdmin_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        Dim startOfMonth As New Date(DateTime.Today.Year, DateTime.Today.Month, 1)
        dpPeriodStart.SelectedDate = startOfMonth
        dpPeriodEnd.SelectedDate = startOfMonth.AddMonths(1).AddDays(-1)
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

    Private Sub btnGenerateCycle_Click(sender As Object, e As RoutedEventArgs) Handles btnGenerateCycle.Click
        If Not dpPeriodStart.SelectedDate.HasValue OrElse Not dpPeriodEnd.SelectedDate.HasValue Then Return
        Dim pStart As Date = dpPeriodStart.SelectedDate.Value
        Dim pEnd As Date = dpPeriodEnd.SelectedDate.Value
        If pEnd < pStart Then
            MessageBox.Show("Period end date cannot be earlier than start date.", "Invalid Dates", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Try
            Dim cnt As Integer = DatabaseHelper.GeneratePayrollCycle(pStart, pEnd)
            MessageBox.Show($"Generated/refreshed {cnt} draft payroll records for {pStart:MMM dd} - {pEnd:MMM dd, yyyy}.",
                            "Cycle Generated", MessageBoxButton.OK, MessageBoxImage.Information)
            LoadPayrollList()
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Payroll Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub btnFinalizeCycle_Click(sender As Object, e As RoutedEventArgs) Handles btnFinalizeCycle.Click
        If Not dpPeriodStart.SelectedDate.HasValue OrElse Not dpPeriodEnd.SelectedDate.HasValue Then Return
        Dim pStart As Date = dpPeriodStart.SelectedDate.Value
        Dim pEnd As Date = dpPeriodEnd.SelectedDate.Value

        Dim confirm = MessageBox.Show($"Finalize payroll cycle {pStart:MMM dd} - {pEnd:MMM dd, yyyy} and notify employees?",
                                      "Confirm Finalization", MessageBoxButton.YesNo, MessageBoxImage.Question)
        If confirm <> MessageBoxResult.Yes Then Return

        Try
            Dim cnt As Integer = DatabaseHelper.FinalizePayrollPeriod(pStart, pEnd)
            MessageBox.Show($"Finalized {cnt} payroll records and notified employees.", "Finalized", MessageBoxButton.OK, MessageBoxImage.Information)
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Payroll Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub dgPayrollAdmin_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles dgPayrollAdmin.SelectionChanged
        _selectedRow = TryCast(dgPayrollAdmin.SelectedItem, PayrollAdminRow)
        If _selectedRow Is Nothing Then Return

        _suppressPreview = True
        lblSelectedPayrollEmp.Text = $"Editing #{_selectedRow.EmployeeID} · {_selectedRow.FullName} ({_selectedRow.JobTitle})"
        txtBaseSalary.Text = _selectedRow.BaseSalary.ToString("F2")
        txtSSS.Text = _selectedRow.SSS.ToString("F2")
        txtPhilHealth.Text = _selectedRow.PhilHealth.ToString("F2")
        txtPagIbig.Text = _selectedRow.PagIbig.ToString("F2")
        _suppressPreview = False
        UpdateLiveNetPreview()
    End Sub

    Private Sub PayrollInput_TextChanged(sender As Object, e As TextChangedEventArgs) Handles txtBaseSalary.TextChanged, txtSSS.TextChanged, txtPhilHealth.TextChanged, txtPagIbig.TextChanged
        If Not _suppressPreview Then UpdateLiveNetPreview()
    End Sub

    Private Sub UpdateLiveNetPreview()
        Dim baseSal As Double = 0, sss As Double = 0, ph As Double = 0, pi As Double = 0
        Double.TryParse(txtBaseSalary.Text, baseSal)
        Double.TryParse(txtSSS.Text, sss)
        Double.TryParse(txtPhilHealth.Text, ph)
        Double.TryParse(txtPagIbig.Text, pi)

        Dim taxable As Double = Math.Max(0.0, baseSal - (sss + ph + pi))
        Dim tax As Double
        If taxable <= 20833.0 Then
            tax = 0.0
        ElseIf taxable <= 33333.0 Then
            tax = Math.Round((taxable - 20833.0) * 0.15, 2)
        ElseIf taxable <= 66667.0 Then
            tax = Math.Round(1875.0 + (taxable - 33333.0) * 0.2, 2)
        Else
            tax = Math.Round(8541.67 + (taxable - 66667.0) * 0.25, 2)
        End If

        lblPreviewTax.Text = $"₱{tax:N2}"
        lblPreviewNet.Text = $"₱{Math.Round(baseSal - (sss + ph + pi + tax), 2):N2}"
    End Sub

    Private Sub btnRefreshPayroll_Click(sender As Object, e As RoutedEventArgs) Handles btnRefreshPayroll.Click
        LoadPayrollList()
    End Sub

    Private Sub btnSavePayroll_Click(sender As Object, e As RoutedEventArgs) Handles btnSavePayroll.Click
        If _selectedRow Is Nothing Then Return
        Dim baseSal As Double, sss As Double, philHealth As Double, pagIbig As Double
        If Not Double.TryParse(txtBaseSalary.Text, baseSal) OrElse Not Double.TryParse(txtSSS.Text, sss) OrElse
           Not Double.TryParse(txtPhilHealth.Text, philHealth) OrElse Not Double.TryParse(txtPagIbig.Text, pagIbig) Then
            MessageBox.Show("Enter valid numeric amounts.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        If MessageBox.Show($"Save compensation update for {_selectedRow.FullName}?", "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question) <> MessageBoxResult.Yes Then Return

        Try
            If DatabaseHelper.UpdateEmployeePayroll(_selectedRow.EmployeeID, _selectedRow.JobRoleID, baseSal, sss, philHealth, pagIbig) Then
                MessageBox.Show($"Compensation updated for {_selectedRow.FullName}.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information)
                LoadPayrollList()
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub
End Class
