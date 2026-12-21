Imports System.Windows.Documents

Public Class Payroll
    Private _currentBreakdown As PayrollBreakdown
    Private _selectedPeriod As PayrollPeriodItem

    Private Sub Payroll_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        LoadPeriods()
    End Sub

    Private Sub LoadPeriods()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            Dim periods = DatabaseHelper.GetPayrollPeriods(emp.EmployeeID)
            cbPayPeriod.ItemsSource = periods
            If periods.Count > 0 Then
                cbPayPeriod.SelectedIndex = 0
            Else
                LoadPayrollData(Nothing, Nothing)
            End If
        Catch ex As Exception
            LoadPayrollData(Nothing, Nothing)
        End Try
    End Sub

    Private Sub cbPayPeriod_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbPayPeriod.SelectionChanged
        _selectedPeriod = TryCast(cbPayPeriod.SelectedItem, PayrollPeriodItem)
        If _selectedPeriod IsNot Nothing Then
            LoadPayrollData(_selectedPeriod.PeriodStart, _selectedPeriod.PeriodEnd)
        End If
    End Sub

    Public Sub LoadPayrollData(periodStart As Date?, periodEnd As Date?)
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Dim periodText As String = If(periodStart.HasValue AndAlso periodEnd.HasValue,
                                      $"{periodStart.Value:MMM dd, yyyy} - {periodEnd.Value:MMM dd, yyyy}",
                                      $"{DateTime.Now:MMMM yyyy}")
        lblPayPeriod.Text = $"Period: {periodText} · Employee #{emp.EmployeeID} ({emp.FullName})"
        lblRoleTitle.Text = $"{emp.JobTitle} Base Rate"

        Try
            _currentBreakdown = DatabaseHelper.GetPayrollByEmployee(emp.EmployeeID, periodStart, periodEnd)
            If _currentBreakdown IsNot Nothing Then
                lblKpiGross.Text = $"₱{_currentBreakdown.GrossEarnings:N2}"
                lblKpiDeductions.Text = $"₱{_currentBreakdown.TotalDeductions:N2}"
                lblKpiNet.Text = $"₱{_currentBreakdown.NetPay:N2}"

                lblBaseSalary.Text = $"₱{_currentBreakdown.BasicSalary:N2}"
                lblOtHours.Text = $"{_currentBreakdown.OvertimeHours:F1} hrs @ 125%"
                lblOtPay.Text = $"₱{_currentBreakdown.OvertimePay:N2}"
                lblLeavePay.Text = $"₱{_currentBreakdown.PaidLeavePay:N2}"
                lblThirteenthMonth.Text = $"₱{_currentBreakdown.ThirteenthMonthPay:N2}"
                lblHolidayPay.Text = $"₱{_currentBreakdown.HolidayPay:N2}"
                lblJobTypeAndTotalTime.Text = $"Schedule: {emp.EmployeeLevel} · Logged Hours: {_currentBreakdown.TotalHoursWorked:F1} hrs"

                lblTardiness.Text = $"₱{_currentBreakdown.AbsenceAndTardiness:N2}"
                lblTax.Text = $"₱{_currentBreakdown.WithholdingTax:N2}"
                lblSSS.Text = $"₱{_currentBreakdown.SSS:N2}"
                lblPhilHealth.Text = $"₱{_currentBreakdown.PhilHealth:N2}"
                lblPagIbig.Text = $"₱{_currentBreakdown.PagIbig:N2}"
            End If
        Catch ex As Exception
            MessageBox.Show("Error loading payroll calculation: " & ex.Message, "Payroll Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub btnPrintPayslip_Click(sender As Object, e As RoutedEventArgs) Handles btnPrintPayslip.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing OrElse _currentBreakdown Is Nothing Then Return

        Dim periodText As String = If(_selectedPeriod IsNot Nothing,
                                      $"{_selectedPeriod.PeriodStart:MMM dd, yyyy} - {_selectedPeriod.PeriodEnd:MMM dd, yyyy} ({_selectedPeriod.Status})",
                                      DateTime.Now.ToString("MMMM yyyy"))

        Dim doc As New FlowDocument() With {
            .FontFamily = New FontFamily("Segoe UI"),
            .FontSize = 12,
            .PagePadding = New Thickness(48)
        }

        doc.Blocks.Add(New Paragraph(New Run("RBAC HRIS PORTAL - OFFICIAL PAYSLIP")) With {
            .FontSize = 18, .FontWeight = FontWeights.Bold,
            .Foreground = New SolidColorBrush(Color.FromRgb(29, 78, 216)),
            .Margin = New Thickness(0, 0, 0, 4)
        })
        doc.Blocks.Add(New Paragraph(New Run($"Pay Period: {periodText}")) With {
            .Foreground = New SolidColorBrush(Color.FromRgb(71, 85, 105)),
            .Margin = New Thickness(0, 0, 0, 14)
        })

        Dim info As New Paragraph()
        info.Inlines.Add(New Bold(New Run("Employee: "))) : info.Inlines.Add($"{emp.FullName} (#{emp.EmployeeID})" & vbLf)
        info.Inlines.Add(New Bold(New Run("Department: "))) : info.Inlines.Add($"{emp.DepartmentName}" & vbLf)
        info.Inlines.Add(New Bold(New Run("Position: "))) : info.Inlines.Add($"{emp.JobTitle} ({emp.EmployeeLevel})")
        doc.Blocks.Add(info)

        Dim lines As String() = {
            "EARNINGS",
            $"  Basic Salary:            ₱{_currentBreakdown.BasicSalary:N2}",
            $"  Overtime Pay:            ₱{_currentBreakdown.OvertimePay:N2} ({_currentBreakdown.OvertimeHours:F1} hrs)",
            $"  Paid Leave Credit:       ₱{_currentBreakdown.PaidLeavePay:N2}",
            $"  13th Month Accrual:      ₱{_currentBreakdown.ThirteenthMonthPay:N2}",
            $"  Holiday Pay:             ₱{_currentBreakdown.HolidayPay:N2}",
            $"  TOTAL GROSS EARNINGS:    ₱{_currentBreakdown.GrossEarnings:N2}",
            "",
            "DEDUCTIONS",
            $"  SSS Contribution:        ₱{_currentBreakdown.SSS:N2}",
            $"  PhilHealth:              ₱{_currentBreakdown.PhilHealth:N2}",
            $"  Pag-IBIG (HDMF):         ₱{_currentBreakdown.PagIbig:N2}",
            $"  Tardiness / Undertime:   ₱{_currentBreakdown.AbsenceAndTardiness:N2}",
            $"  Withholding Tax:         ₱{_currentBreakdown.WithholdingTax:N2}",
            $"  TOTAL DEDUCTIONS:        ₱{_currentBreakdown.TotalDeductions:N2}",
            "",
            $"NET TAKE-HOME PAY:         ₱{_currentBreakdown.NetPay:N2}"
        }
        doc.Blocks.Add(New Paragraph(New Run(String.Join(vbLf, lines))) With {
            .FontFamily = New FontFamily("Consolas"),
            .Margin = New Thickness(0, 12, 0, 16)
        })

        Dim dlg As New PrintDialog()
        If dlg.ShowDialog() = True Then
            Dim idp As IDocumentPaginatorSource = doc
            dlg.PrintDocument(idp.DocumentPaginator, $"Payslip - {emp.FullName}")
        End If
    End Sub
End Class
