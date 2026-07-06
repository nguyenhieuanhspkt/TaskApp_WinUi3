using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using TaskApp_WinUI3.Helpers;
using Windows.Foundation;
using Windows.Foundation.Collections;

namespace TaskApp_WinUI3.Views
{
    public sealed partial class NewTaskForm : UserControl
    {
        public NewTaskForm()
        {
            this.InitializeComponent();
            if (ConfigLoader.IsPrivateRootOwner())
            {
                TargetUserInput.Visibility = Visibility.Visible;
            }
        }

        private void OnPrivateCheckChanged(object sender, RoutedEventArgs e)
        {
            if (!ConfigLoader.IsPrivateRootOwner()) return;
            TargetUserInput.IsEnabled = PrivateCheck.IsChecked == true;
        }
    }
}
