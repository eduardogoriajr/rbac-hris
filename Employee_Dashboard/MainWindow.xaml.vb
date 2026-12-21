Public Class MainWindow

    Private Sub MainWindow_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        ' Pre-fill for quick testing or focus username
        txtuser.Focus()
    End Sub

    Private Sub lblaccreq_MouseEnter(sender As Object, e As MouseEventArgs) Handles lblaccreq.MouseEnter
        lblaccreq.Foreground = New SolidColorBrush(Colors.White)
        lblaccreq.TextDecorations = TextDecorations.Underline
    End Sub

    Private Sub lblaccreq_MouseLeave(sender As Object, e As MouseEventArgs) Handles lblaccreq.MouseLeave
        Dim primaryColor As Color = DirectCast(Application.Current.FindResource("petal_pink"), Color)
        lblaccreq.Foreground = New SolidColorBrush(primaryColor)
        lblaccreq.TextDecorations = Nothing
    End Sub

    Private Sub chkunhide_Checked(sender As Object, e As RoutedEventArgs)
        txtpass.Text = pwbpass.Password
        txtpass.Visibility = Visibility.Visible
        pwbpass.Visibility = Visibility.Collapsed
    End Sub

    Private Sub chkunhide_Unchecked(sender As Object, e As RoutedEventArgs)
        pwbpass.Password = txtpass.Text
        pwbpass.Visibility = Visibility.Visible
        txtpass.Visibility = Visibility.Collapsed
    End Sub

    Private Sub lblaccreq_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles lblaccreq.MouseDown
        Dim accReq As New AccountRequest()
        accReq.Show()
        Me.Hide()
    End Sub

    Private Sub btnlogin_Click(sender As Object, e As RoutedEventArgs) Handles btnlogin.Click
        PerformLogin()
    End Sub

    Private Sub txtuser_KeyDown(sender As Object, e As KeyEventArgs) Handles txtuser.KeyDown
        If e.Key = Key.Enter Then
            If chkunhide.IsChecked = True Then
                txtpass.Focus()
            Else
                pwbpass.Focus()
            End If
        End If
    End Sub

    Private Sub pwbpass_KeyDown(sender As Object, e As KeyEventArgs) Handles pwbpass.KeyDown
        If e.Key = Key.Enter Then
            PerformLogin()
        End If
    End Sub

    Private Sub txtpass_KeyDown(sender As Object, e As KeyEventArgs) Handles txtpass.KeyDown
        If e.Key = Key.Enter Then
            PerformLogin()
        End If
    End Sub

    Private Sub PerformLogin()
        lblError.Visibility = Visibility.Collapsed
        Dim username As String = txtuser.Text.Trim()
        Dim password As String = If(chkunhide.IsChecked = True, txtpass.Text, pwbpass.Password)

        If String.IsNullOrWhiteSpace(username) OrElse String.IsNullOrWhiteSpace(password) Then
            lblError.Text = "Please enter both username and password."
            lblError.Visibility = Visibility.Visible
            Return
        End If

        Try
            Dim emp As Employee = DatabaseHelper.AuthenticateUser(username, password)
            If emp IsNot Nothing Then
                UserSession.Initialize(emp, username)

                Dim dash As New Dashboard()
                dash.Show()
                Me.Close()
            Else
                lblError.Text = "Invalid username or password. Please try again."
                lblError.Visibility = Visibility.Visible
            End If
        Catch ex As Exception
            lblError.Text = "Database connection error: " & ex.Message
            lblError.Visibility = Visibility.Visible
        End Try
    End Sub
End Class
