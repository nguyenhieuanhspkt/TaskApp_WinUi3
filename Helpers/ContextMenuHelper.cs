using System;
using System.Linq;
using Microsoft.UI.Xaml.Controls;
using TaskApp_WinUI3.Models;
using TaskApp_WinUI3.ViewModels;

namespace TaskApp_WinUI3.Helpers
{
    public static class ContextMenuHelper
    {
        public static MenuFlyout BuildTaskFlyout(TaskListViewModel viewModel, TaskItem task)
        {
            var flyout = new MenuFlyout();

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Mở thư mục OneDrive",
                Icon = new FontIcon { Glyph = "\uE8B7" },
                Command = viewModel.OpenFolderCommand,
                CommandParameter = task
            });

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Gửi ý kiến",
                Icon = new FontIcon { Glyph = "\uE736" },
                Command = viewModel.SendCommand,
                CommandParameter = task
            });

            bool isCompleted = string.Equals(task.Status, "done", StringComparison.OrdinalIgnoreCase);
            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = isCompleted ? "Rà soát lại tiến độ" : "Hoàn thành",
                Icon = new FontIcon { Glyph = "\uE73E" },
                Command = viewModel.FinalizeCommand,
                CommandParameter = task
            });

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Chỉnh sửa",
                Icon = new FontIcon { Glyph = "\uE70F" },
                Command = viewModel.EditCommand,
                CommandParameter = task
            });

            flyout.Items.Add(new MenuFlyoutSeparator());

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Lịch sử",
                Icon = new FontIcon { Glyph = "\uE81C" },
                Command = viewModel.ShowHistoryCommand,
                CommandParameter = task
            });

            if (viewModel.CanManagePermissions(task))
            {
                flyout.Items.Add(new MenuFlyoutItem
                {
                    Text = "Quản lý quyền",
                    Icon = new FontIcon { Glyph = "\uE715" },
                    Command = viewModel.ManagePermissionsCommand,
                    CommandParameter = task
                });
            }
            else
            {
                flyout.Items.Add(new MenuFlyoutItem
                {
                    Text = "Yêu cầu quyền truy cập",
                    Icon = new FontIcon { Glyph = "\uE715" },
                    Command = viewModel.RequestAccessCommand,
                    CommandParameter = task
                });
            }

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Link chuyển file",
                Icon = new FontIcon { Glyph = "\uE71B" },
                Command = viewModel.TransferLinkCommand,
                CommandParameter = task
            });

            if (string.Equals(task.Status, "done", StringComparison.OrdinalIgnoreCase)
                && task.FinalReport?.Count > 0)
            {
                flyout.Items.Add(new MenuFlyoutSeparator());
                
                flyout.Items.Add(new MenuFlyoutItem
                {
                    Text = "📑 Xuất Mẫu 01 TTD",
                    Icon = new FontIcon { Glyph = "\uE736" },
                    Command = viewModel.ExportWordCommand,
                    CommandParameter = task
                });

                flyout.Items.Add(new MenuFlyoutItem
                {
                    Text = "📦 Lưu file PDF vào Kho lưu trữ",
                    Icon = new FontIcon { Glyph = "\uE8B7" },
                    Command = viewModel.SavePdfCommand,
                    CommandParameter = task
                });
            }

            flyout.Items.Add(new MenuFlyoutSeparator());

            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = "Xóa",
                Icon = new FontIcon { Glyph = "\uE74D" },
                Command = viewModel.DeleteCommand,
                CommandParameter = task
            });

            return flyout;
        }
    }
}
