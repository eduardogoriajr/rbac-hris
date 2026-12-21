Imports System.Globalization
Imports System.Windows.Data

Public Class InverseBoolToVisibilityConverter
    Implements IValueConverter

    Public Shared ReadOnly Instance As New InverseBoolToVisibilityConverter()

    Public Function Convert(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.Convert
        If TypeOf value Is Boolean Then
            Return If(CBool(value), Visibility.Collapsed, Visibility.Visible)
        End If
        Return Visibility.Visible
    End Function

    Public Function ConvertBack(value As Object, targetType As Type, parameter As Object, culture As CultureInfo) As Object Implements IValueConverter.ConvertBack
        Throw New NotImplementedException()
    End Function
End Class
