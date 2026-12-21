Public Class Notification
    Private ReadOnly _parentDash As Dashboard
    Private _allNotifs As List(Of NotificationItem) = New List(Of NotificationItem)()
    Private _isLoaded As Boolean = False

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Sub New(parentDashboard As Dashboard)
        InitializeComponent()
        _parentDash = parentDashboard
    End Sub

    Private Sub Notification_Loaded(sender As Object, e As RoutedEventArgs) Handles MyBase.Loaded
        _isLoaded = True
        LoadNotifications()
    End Sub

    Public Sub LoadNotifications()
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            _allNotifs = DatabaseHelper.GetNotifications(emp.EmployeeID)
            ApplyFilter()
        Catch ex As Exception
            If icNotifications IsNot Nothing Then icNotifications.ItemsSource = Nothing
            If pnlEmptyNotifs IsNot Nothing Then pnlEmptyNotifs.Visibility = Visibility.Visible
        End Try

        If _parentDash IsNot Nothing Then
            _parentDash.UpdateNotificationBadge()
        End If
    End Sub

    Private Sub ApplyFilter()
        If Not _isLoaded OrElse pnlEmptyNotifs Is Nothing OrElse icNotifications Is Nothing Then Return

        If _allNotifs Is Nothing OrElse _allNotifs.Count = 0 Then
            icNotifications.ItemsSource = Nothing
            pnlEmptyNotifs.Visibility = Visibility.Visible
            Return
        End If

        Dim filteredList As List(Of NotificationItem) = _allNotifs

        If cbFilter IsNot Nothing AndAlso cbFilter.SelectedItem IsNot Nothing Then
            Dim selected = CType(cbFilter.SelectedItem, ComboBoxItem).Content.ToString()
            Select Case selected.ToLower()
                Case "unread"
                    filteredList = _allNotifs.Where(Function(n) Not n.IsRead).ToList()
                Case "read"
                    filteredList = _allNotifs.Where(Function(n) n.IsRead).ToList()
            End Select
        End If

        If filteredList IsNot Nothing AndAlso filteredList.Count > 0 Then
            icNotifications.ItemsSource = filteredList
            pnlEmptyNotifs.Visibility = Visibility.Collapsed
        Else
            icNotifications.ItemsSource = Nothing
            pnlEmptyNotifs.Visibility = Visibility.Visible
        End If
    End Sub

    Private Sub cbFilter_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbFilter.SelectionChanged
        If Not _isLoaded Then Return
        ApplyFilter()
    End Sub

    Private Sub btnMarkAllRead_Click(sender As Object, e As RoutedEventArgs) Handles btnMarkAllRead.Click
        Dim emp As Employee = UserSession.CurrentEmployee
        If emp Is Nothing Then Return

        Try
            DatabaseHelper.MarkAllNotificationsAsRead(emp.EmployeeID)
            LoadNotifications()
        Catch ex As Exception
            MessageBox.Show("Error updating notifications: " & ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    Public Sub btnItemMarkRead_Click(sender As Object, e As RoutedEventArgs)
        Dim btn = TryCast(sender, Button)
        If btn Is Nothing OrElse btn.Tag Is Nothing Then Return

        Dim notifId As Integer = Convert.ToInt32(btn.Tag)
        Try
            DatabaseHelper.MarkNotificationAsRead(notifId)
            LoadNotifications()
        Catch ex As Exception
        End Try
    End Sub

    Public Sub btnItemDelete_Click(sender As Object, e As RoutedEventArgs)
        Dim btn = TryCast(sender, Button)
        If btn Is Nothing OrElse btn.Tag Is Nothing Then Return

        Dim notifId As Integer = Convert.ToInt32(btn.Tag)
        Try
            DatabaseHelper.DeleteNotification(notifId)
            LoadNotifications()
        Catch ex As Exception
        End Try
    End Sub
End Class
