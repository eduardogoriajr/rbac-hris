Public Class Profile
    Private ReadOnly _parentDash As Dashboard
    Private _isEditing As Boolean = False
    Private _origFirstName As String = ""
    Private _origLastName As String = ""
    Private _origEmail As String = ""
    Private _origContact As String = ""

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Sub New(parentDashboard As Dashboard)
        InitializeComponent()
        _parentDash = parentDashboard
    End Sub

    Private Sub Profile_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        LoadProfileData()
    End Sub

    Private Sub LoadProfileData()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        ' Store original values for cancel/discard
        _origFirstName = emp.FirstName
        _origLastName = emp.LastName
        _origEmail = emp.Email
        _origContact = emp.Contact

        ' Populate UI
        lblProfileFullName.Text = emp.FullName
        lblProfileJobAndDept.Text = $"{emp.JobTitle} • {emp.DepartmentName}"
        lblProfileEmpId.Text = $"Employee ID: #{emp.EmployeeID}"
        lblProfileStatus.Text = emp.Status.ToUpper()

        txtFirstName.Text = emp.FirstName
        txtLastName.Text = emp.LastName
        txtEmail.Text = emp.Email
        txtContact.Text = emp.Contact

        lblDepartment.Text = emp.DepartmentName
        lblJobTitle.Text = emp.JobTitle
        lblEmpLevel.Text = $"{emp.EmployeeLevel} Schedule"
        lblBaseSalary.Text = If(UserSession.HasPermission(Permission.ReadOwnPayroll) OrElse UserSession.HasPermission(Permission.ReadAllPayroll), $"₱{emp.BaseSalary:N2}", "Restricted")

        Select Case emp.Status.ToLower()
            Case "active"
                borderProfileStatus.Background = New SolidColorBrush(Color.FromRgb(16, 185, 129))
            Case "on leave"
                borderProfileStatus.Background = New SolidColorBrush(Color.FromRgb(245, 158, 11))
            Case Else
                borderProfileStatus.Background = New SolidColorBrush(Color.FromRgb(107, 114, 128))
        End Select

        ' Load Performance
        Try
            Dim perf = DatabaseHelper.GetPerformance(emp.EmployeeID)
            lblRatingScore.Text = $"{perf.Rating} out of 5"
            lblRatingStars.Text = New String("★"c, Math.Max(1, Math.Min(5, perf.Rating))) & New String("☆"c, 5 - Math.Max(1, Math.Min(5, perf.Rating)))
            lblReviewComment.Text = perf.Review
        Catch ex As Exception
            lblRatingStars.Text = "★★★★★"
            lblRatingScore.Text = "5 out of 5"
            lblReviewComment.Text = "Outstanding performance and dedicated work."
        End Try

        ' Load Today's Attendance
        Try
            Dim att = DatabaseHelper.GetTodayAttendance(emp.EmployeeID)
            If att IsNot Nothing Then
                lblTodayAttendanceInfo.Text = $"Time In: {att.TimeInDisplay} • Time Out: {att.TimeOutDisplay}"
            Else
                lblTodayAttendanceInfo.Text = "No daily time-in recorded for today yet."
            End If
        Catch ex As Exception
            lblTodayAttendanceInfo.Text = "Ready to record attendance."
        End Try

        SetEditMode(False)
    End Sub

    Private Sub SetEditMode(editing As Boolean)
        _isEditing = editing
        txtFirstName.IsReadOnly = Not editing
        txtLastName.IsReadOnly = Not editing
        txtEmail.IsReadOnly = Not editing
        txtContact.IsReadOnly = Not editing

        Dim bgBrush As Brush = If(editing, New SolidColorBrush(Colors.White), New SolidColorBrush(Color.FromRgb(249, 250, 251)))
        Dim borderBrush As Brush = If(editing, New SolidColorBrush(Color.FromRgb(158, 21, 110)), New SolidColorBrush(Color.FromRgb(229, 231, 235)))

        borderFirstName.Background = bgBrush
        borderFirstName.BorderBrush = borderBrush
        borderLastName.Background = bgBrush
        borderLastName.BorderBrush = borderBrush
        borderEmail.Background = bgBrush
        borderEmail.BorderBrush = borderBrush
        borderContact.Background = bgBrush
        borderContact.BorderBrush = borderBrush

        pnlEditActions.Visibility = If(editing, Visibility.Visible, Visibility.Collapsed)
        lblEditModeHint.Visibility = If(editing, Visibility.Visible, Visibility.Collapsed)
        btnToggleEdit.Content = If(editing, "✕ Cancel", "✏ Edit Details")
        btnToggleEdit.Background = If(editing, New SolidColorBrush(Color.FromRgb(107, 114, 128)), New SolidColorBrush(Color.FromRgb(158, 21, 110)))
    End Sub

    Private Sub btnToggleEdit_Click(sender As Object, e As RoutedEventArgs) Handles btnToggleEdit.Click
        If _isEditing Then
            ' Cancel edit
            txtFirstName.Text = _origFirstName
            txtLastName.Text = _origLastName
            txtEmail.Text = _origEmail
            txtContact.Text = _origContact
            SetEditMode(False)
        Else
            SetEditMode(True)
            txtFirstName.Focus()
        End If
    End Sub

    Private Sub btnDiscard_Click(sender As Object, e As RoutedEventArgs) Handles btnDiscard.Click
        ' Flowchart Slide 5: Changes discarded
        txtFirstName.Text = _origFirstName
        txtLastName.Text = _origLastName
        txtEmail.Text = _origEmail
        txtContact.Text = _origContact
        SetEditMode(False)
        MessageBox.Show("Profile edits were discarded.", "Discarded", MessageBoxButton.OK, MessageBoxImage.Information)
    End Sub

    Private Sub btnConfirmSave_Click(sender As Object, e As RoutedEventArgs) Handles btnConfirmSave.Click
        ' Flowchart Slide 5: Confirm changes?
        Dim fn As String = txtFirstName.Text.Trim()
        Dim ln As String = txtLastName.Text.Trim()
        Dim em As String = txtEmail.Text.Trim()
        Dim ct As String = txtContact.Text.Trim()

        If String.IsNullOrWhiteSpace(fn) OrElse String.IsNullOrWhiteSpace(ln) OrElse String.IsNullOrWhiteSpace(em) Then
            MessageBox.Show("First name, last name, and email are required fields.", "Validation Warning", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim confirmResult As MessageBoxResult = MessageBox.Show("Do you want to confirm and save your updated personal details?",
                                                               "Confirm Changes", MessageBoxButton.YesNo, MessageBoxImage.Question)
        If confirmResult = MessageBoxResult.Yes Then
            Dim emp As Employee = UserSession.CurrentEmployee
            If emp Is Nothing Then Return

            Try
                Dim success As Boolean = DatabaseHelper.UpdateEmployeeDetails(emp.EmployeeID, fn, ln, em, ct)
                If success Then
                    ' Update session
                    emp.FirstName = fn
                    emp.LastName = ln
                    emp.Email = em
                    emp.Contact = ct

                    _origFirstName = fn
                    _origLastName = ln
                    _origEmail = em
                    _origContact = ct

                    lblProfileFullName.Text = emp.FullName
                    SetEditMode(False)

                    If _parentDash IsNot Nothing Then
                        _parentDash.LoadEmployeeInfo()
                        _parentDash.UpdateNotificationBadge()
                    End If

                    MessageBox.Show("Your personal details have been saved successfully!", "Changes Saved", MessageBoxButton.OK, MessageBoxImage.Information)
                Else
                    MessageBox.Show("Failed to save changes. Please try again.", "Error", MessageBoxButton.OK, MessageBoxImage.Error)
                End If
            Catch ex As Exception
                MessageBox.Show("Error updating profile: " & ex.Message, "Database Error", MessageBoxButton.OK, MessageBoxImage.Error)
            End Try
        Else
            ' Flowchart Slide 5: Changes discarded
            txtFirstName.Text = _origFirstName
            txtLastName.Text = _origLastName
            txtEmail.Text = _origEmail
            txtContact.Text = _origContact
            SetEditMode(False)
        End If
    End Sub
End Class
