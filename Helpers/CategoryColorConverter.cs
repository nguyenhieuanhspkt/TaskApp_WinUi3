using Microsoft.UI;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using System;

namespace TaskApp_WinUI3.Converters
{
    public class CategoryColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            // 1. Kiểm tra null an toàn nhất
            if (value == null) return new SolidColorBrush(Colors.LightGray);

            // 2. Chuyển đổi an toàn
            string category = value.ToString()?.ToLower() ?? "";

            // 3. Logic màu
            return category switch
            {
                "dau_thau" => new SolidColorBrush(Colors.Orange),
                "du_toan" => new SolidColorBrush(Colors.DodgerBlue),
                "tham_tra" => new SolidColorBrush(Colors.Teal),
                _ => new SolidColorBrush(Colors.LightGray)
            };
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
            => throw new NotImplementedException();
    }
}