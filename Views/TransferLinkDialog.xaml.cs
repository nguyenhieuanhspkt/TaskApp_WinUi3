using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class TransferLinkDialog : ContentDialog
    {
        public TransferLinkDialog(string link, string folderName, string serverIp)
        {
            InitializeComponent();
            LinkTextBox.Text = link;
            StatusText.Text = $"Máy chủ LAN: {serverIp} | Thư mục: {folderName}";
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var pkg = new Windows.ApplicationModel.DataTransfer.DataPackage();
                pkg.SetText(LinkTextBox.Text);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(pkg);
                CopyButton.Content = "Đã sao chép!";
            }
            catch { }
        }
    }
}
