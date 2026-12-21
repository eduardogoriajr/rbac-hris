Public Class AccountRequest
    Private Sub lblreturnlogin_MouseEnter(sender As Object, e As MouseEventArgs) Handles lblreturnlogin.MouseEnter
        lblreturnlogin.Foreground = New SolidColorBrush(Color.FromRgb(75, 41, 107)) ' indigo_velvet
        lblreturnlogin.TextDecorations = TextDecorations.Underline
    End Sub

    Private Sub lblreturnlogin_MouseLeave(sender As Object, e As MouseEventArgs) Handles lblreturnlogin.MouseLeave
        lblreturnlogin.Foreground = New SolidColorBrush(Color.FromRgb(158, 21, 110)) ' BGPink
        lblreturnlogin.TextDecorations = Nothing
    End Sub

    Private Sub lblreturnlogin_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles lblreturnlogin.MouseDown
        Dim login As New MainWindow()
        login.Show()
        Me.Close()
    End Sub

    Private Sub btnsubmit_Click(sender As Object, e As RoutedEventArgs) Handles btnsubmit.Click
        lblMessage.Visibility = Visibility.Collapsed

        Dim fn As String = txtFirstName.Text.Trim()
        Dim ln As String = txtLastName.Text.Trim()
        Dim em As String = txtEmail.Text.Trim()
        Dim co As String = txtContact.Text.Trim()
        Dim un As String = txtUsername.Text.Trim()
        Dim pw As String = pwbPassword.Password.Trim()

        If String.IsNullOrWhiteSpace(fn) OrElse String.IsNullOrWhiteSpace(ln) OrElse
           String.IsNullOrWhiteSpace(em) OrElse String.IsNullOrWhiteSpace(un) OrElse String.IsNullOrWhiteSpace(pw) Then
            lblMessage.Text = "Please fill in all required fields."
            lblMessage.Foreground = New SolidColorBrush(Color.FromRgb(220, 38, 38))
            lblMessage.Visibility = Visibility.Visible
            Return
        End If

        Try
            Dim success As Boolean = DatabaseHelper.SubmitAccountRequest(fn, ln, em, co, un, pw)
            If success Then
                MessageBox.Show("Your account request has been successfully submitted! Admin will review your registration.",
                                "Request Submitted", MessageBoxButton.OK, MessageBoxImage.Information)
                Dim login As New MainWindow()
                login.Show()
                Me.Close()
            Else
                lblMessage.Text = "Failed to submit request. Please try again."
                lblMessage.Foreground = New SolidColorBrush(Color.FromRgb(220, 38, 38))
                lblMessage.Visibility = Visibility.Visible
            End If
        Catch ex As Exception
            lblMessage.Text = "Error: " & ex.Message
            lblMessage.Foreground = New SolidColorBrush(Color.FromRgb(220, 38, 38))
            lblMessage.Visibility = Visibility.Visible
        End Try
    End Sub
End Class
