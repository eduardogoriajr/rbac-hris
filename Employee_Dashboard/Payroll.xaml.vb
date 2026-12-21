Public Class Payroll
    Private _currentBreakdown As PayrollBreakdown

    Private Sub Payroll_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        LoadPayrollData()
    End Sub

    Public Sub LoadPayrollData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        lblPayPeriod.Text = $"Payroll Period: {DateTime.Now:MMMM yyyy} Cycle • Employee #{emp.EmployeeID} ({emp.FullName})"
        lblRoleTitle.Text = $"{emp.JobTitle} Base Rate"

        Try
            _currentBreakdown = DatabaseHelper.GetPayrollData(emp.EmployeeID)
            If _currentBreakdown IsNot Nothing Then
                ' Executive KPI Cards
                lblKpiGross.Text = $"₱{_currentBreakdown.GrossEarnings:N2}"
                lblKpiDeductions.Text = $"₱{_currentBreakdown.TotalDeductions:N2}"
                lblKpiNet.Text = $"₱{_currentBreakdown.NetPay:N2}"

                ' Earnings
                lblBaseSalary.Text = $"₱{_currentBreakdown.BasicSalary:N2}"
                lblOtHours.Text = $"{_currentBreakdown.OvertimeHours:F1} hrs overtime @ 125% rate"
                lblOtPay.Text = $"₱{_currentBreakdown.OvertimePay:N2}"
                lblLeavePay.Text = $"₱{_currentBreakdown.PaidLeavePay:N2}"
                lblThirteenthMonth.Text = $"₱{_currentBreakdown.ThirteenthMonthPay:N2}"
                lblHolidayPay.Text = $"₱{_currentBreakdown.HolidayPay:N2}"
                lblJobTypeAndTotalTime.Text = $"Job Type: {emp.EmployeeLevel} • Total Logged Hours: {_currentBreakdown.TotalHoursWorked:F1} hrs"

                ' Deductions
                lblTardiness.Text = $"₱{_currentBreakdown.AbsenceAndTardiness:N2}"
                lblTax.Text = $"₱{_currentBreakdown.WithholdingTax:N2}"
                lblSSS.Text = $"₱{_currentBreakdown.SSS:N2}"
                lblPhilHealth.Text = $"₱{_currentBreakdown.PhilHealth:N2}"
                lblPagIbig.Text = $"₱{_currentBreakdown.PagIbig:N2}"
            End If
        Catch ex As Exception
            MessageBox.Show("Error loading payroll calculation: " & ex.Message, "Payroll Calculation Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Private Sub btnPrintPayslip_Click(sender As Object, e As RoutedEventArgs) Handles btnPrintPayslip.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing OrElse _currentBreakdown Is Nothing Then Return

        Dim summary As String =
            "=====================================================" & vbCrLf &
            "               OFFICIAL PAYSLIP SUMMARY              " & vbCrLf &
            "=====================================================" & vbCrLf &
            $"Employee Name   : {emp.FullName}" & vbCrLf &
            $"Employee ID     : #{emp.EmployeeID}" & vbCrLf &
            $"Job Role        : {emp.JobTitle} ({emp.DepartmentName})" & vbCrLf &
            $"Employee Level  : {emp.EmployeeLevel}" & vbCrLf &
            $"Payroll Period  : {DateTime.Now:MMMM yyyy}" & vbCrLf &
            "-----------------------------------------------------" & vbCrLf &
            "EARNINGS & INCENTIVES:" & vbCrLf &
            $"  • Basic Salary         : ₱{_currentBreakdown.BasicSalary,12:N2}" & vbCrLf &
            $"  • Overtime Pay         : ₱{_currentBreakdown.OvertimePay,12:N2} ({_currentBreakdown.OvertimeHours:F1} hrs)" & vbCrLf &
            $"  • Paid Leave Credit    : ₱{_currentBreakdown.PaidLeavePay,12:N2}" & vbCrLf &
            $"  • 13th Month Accrual   : ₱{_currentBreakdown.ThirteenthMonthPay,12:N2}" & vbCrLf &
            $"  • Holiday Pay          : ₱{_currentBreakdown.HolidayPay,12:N2}" & vbCrLf &
            $"  >> TOTAL GROSS PAY     : ₱{_currentBreakdown.GrossEarnings,12:N2}" & vbCrLf &
            "-----------------------------------------------------" & vbCrLf &
            "STATUTORY & ATTENDANCE DEDUCTIONS:" & vbCrLf &
            $"  • SSS Contribution     : ₱{_currentBreakdown.SSS,12:N2}" & vbCrLf &
            $"  • PhilHealth           : ₱{_currentBreakdown.PhilHealth,12:N2}" & vbCrLf &
            $"  • Pag-IBIG Fund        : ₱{_currentBreakdown.PagIbig,12:N2}" & vbCrLf &
            $"  • Tardiness / Absence  : ₱{_currentBreakdown.AbsenceAndTardiness,12:N2}" & vbCrLf &
            $"  • Withholding Tax      : ₱{_currentBreakdown.WithholdingTax,12:N2}" & vbCrLf &
            $"  >> TOTAL DEDUCTIONS    : ₱{_currentBreakdown.TotalDeductions,12:N2}" & vbCrLf &
            "=====================================================" & vbCrLf &
            $"  >>> NET TAKE-HOME PAY  : ₱{_currentBreakdown.NetPay,12:N2}" & vbCrLf &
            "=====================================================" & vbCrLf &
            "Status: Processed & Verified by Payroll System"

        MessageBox.Show(summary, $"Payslip Summary - {emp.FullName}", MessageBoxButton.OK, MessageBoxImage.Information)
    End Sub
End Class
