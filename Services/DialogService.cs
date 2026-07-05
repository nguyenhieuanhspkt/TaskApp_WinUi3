using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TaskApp_WinUI3.Models;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace TaskApp_WinUI3.Services
{
    public class DialogService
    {
        private XamlRoot? _xamlRoot;
        private Microsoft.UI.Dispatching.DispatcherQueue? _dispatcherQueue;
        private IntPtr _windowHandle;

        public void Initialize(XamlRoot xamlRoot)
        {
            _xamlRoot = xamlRoot;
            _dispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            if (xamlRoot?.ContentIslandEnvironment != null)
            {
                var windowId = xamlRoot.ContentIslandEnvironment.AppWindowId;
                _windowHandle = Microsoft.UI.Win32Interop.GetWindowFromWindowId(windowId);
            }
            if (_windowHandle == IntPtr.Zero)
                _windowHandle = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
        }

        public async Task ShowErrorAsync(string title, string content)
        {
            if (_xamlRoot == null) return;

            var tcs = new TaskCompletionSource<bool>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                int retries = 5;
                while (retries > 0)
                {
                    try
                    {
                        ContentDialog dialog = new()
                        {
                            Title = title,
                            Content = content,
                            CloseButtonText = "OK",
                            XamlRoot = _xamlRoot
                        };
                        await dialog.ShowAsync();
                        tcs.SetResult(true);
                        return;
                    }
                    catch (System.Runtime.InteropServices.COMException ex)
                        when (ex.Message.Contains("Only a single ContentDialog") || ex.HResult == unchecked((int)0x8000000A))
                    {
                        retries--;
                        await Task.Delay(300);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[DialogService] Error: {ex.Message}");
                        tcs.SetException(ex);
                        return;
                    }
                }
                tcs.SetResult(false);
            });
            await tcs.Task;
        }

        public async Task<bool> ShowConfirmAsync(string title, string content, string primaryText = "Có")
        {
            if (_xamlRoot == null) return false;

            var tcs = new TaskCompletionSource<bool>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    ContentDialog dialog = new()
                    {
                        Title = title,
                        Content = content,
                        PrimaryButtonText = primaryText,
                        CloseButtonText = "Không",
                        DefaultButton = ContentDialogButton.Primary,
                        XamlRoot = _xamlRoot
                    };
                    var result = await dialog.ShowAsync();
                    tcs.SetResult(result == ContentDialogResult.Primary);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowConfirm Error: {ex.Message}");
                    tcs.SetResult(false);
                }
            });
            return await tcs.Task;
        }

        public async Task<ContentDialogResult> ShowThreeWayAsync(
            string title, string content,
            string primaryText, string secondaryText, string closeText = "Hủy",
            ContentDialogButton defaultButton = ContentDialogButton.Primary)
        {
            if (_xamlRoot == null) return ContentDialogResult.None;

            var tcs = new TaskCompletionSource<ContentDialogResult>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    ContentDialog dialog = new()
                    {
                        Title = title,
                        Content = content,
                        PrimaryButtonText = primaryText,
                        SecondaryButtonText = secondaryText,
                        CloseButtonText = closeText,
                        DefaultButton = defaultButton,
                        XamlRoot = _xamlRoot
                    };
                    var result = await dialog.ShowAsync();
                    tcs.SetResult(result);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowThreeWay Error: {ex.Message}");
                    tcs.SetResult(ContentDialogResult.None);
                }
            });
            return await tcs.Task;
        }

        public async Task<bool> ShowSuccessWithOpenAsync(string title, string content, string filePath)
        {
            if (_xamlRoot == null) return false;

            var tcs = new TaskCompletionSource<bool>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    ContentDialog dialog = new()
                    {
                        Title = title,
                        Content = $"{content}\n\nBạn có muốn mở file này không?",
                        PrimaryButtonText = "Mở file",
                        CloseButtonText = "Đóng",
                        XamlRoot = _xamlRoot
                    };
                    var result = await dialog.ShowAsync();
                    tcs.SetResult(result == ContentDialogResult.Primary);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowSuccessWithOpen Error: {ex.Message}");
                    tcs.SetResult(false);
                }
            });
            return await tcs.Task;
        }

        public async Task<StorageFile?> PickFileAsync(string fileTypeFilter)
        {
            if (_xamlRoot == null) return null;

            var tcs = new TaskCompletionSource<StorageFile?>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var picker = new FileOpenPicker
                    {
                        ViewMode = PickerViewMode.List,
                        SuggestedStartLocation = PickerLocationId.DocumentsLibrary
                    };
                    picker.FileTypeFilter.Add(fileTypeFilter);
                    InitializeWithWindow.Initialize(picker, _windowHandle);

                    var file = await picker.PickSingleFileAsync();
                    tcs.SetResult(file);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] PickFile Error: {ex.Message}");
                    tcs.SetResult(null);
                }
            });
            return await tcs.Task;
        }

        public async Task<string?> PickDocTypeAsync(string[] options)
        {
            if (_xamlRoot == null) return null;

            var tcs = new TaskCompletionSource<string?>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var combo = new ComboBox
                    {
                        ItemsSource = options,
                        SelectedIndex = 0,
                        Margin = new Thickness(0, 12, 0, 0)
                    };
                    var panel = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = "Đây là loại báo cáo thẩm định gì?", TextWrapping = TextWrapping.Wrap },
                            combo
                        },
                        Spacing = 8
                    };

                    ContentDialog dialog = new()
                    {
                        Title = "Loại báo cáo thẩm định",
                        Content = panel,
                        PrimaryButtonText = "Chọn",
                        CloseButtonText = "Hủy",
                        XamlRoot = _xamlRoot
                    };

                    if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                    {
                        tcs.SetResult(null);
                        return;
                    }

                    string chosen = combo.SelectedItem as string ?? "";
                    tcs.SetResult(!string.IsNullOrEmpty(chosen) ? $"{chosen} - " : null);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] PickDocType Error: {ex.Message}");
                    tcs.SetResult(null);
                }
            });
            return await tcs.Task;
        }

        public async Task<string?> AskGroupIdAsync()
        {
            if (_xamlRoot == null) return null;

            var tcs = new TaskCompletionSource<string?>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var input = new TextBox { PlaceholderText = "VD: GT45", Margin = new Thickness(0, 12, 0, 0) };
                    var panel = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = "Hồ sơ này chưa có mã nhóm. Vui lòng nhập mã nhóm để tạo thư mục lưu trữ:", TextWrapping = TextWrapping.Wrap },
                            input
                        },
                        Spacing = 8
                    };

                    ContentDialog dialog = new()
                    {
                        Title = "Mã nhóm",
                        Content = panel,
                        PrimaryButtonText = "Lưu",
                        CloseButtonText = "Hủy",
                        XamlRoot = _xamlRoot
                    };

                    if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                    {
                        tcs.SetResult(null);
                        return;
                    }

                    string gId = (input.Text ?? "").Trim().ToUpper();
                    tcs.SetResult(!string.IsNullOrEmpty(gId) ? gId : null);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] AskGroupId Error: {ex.Message}");
                    tcs.SetResult(null);
                }
            });
            return await tcs.Task;
        }

        public async Task<Dictionary<string, string>?> ShowFinalReviewAsync(TaskItem task)
        {
            if (_xamlRoot == null) return null;

            var tcs = new TaskCompletionSource<Dictionary<string, string>?>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var finalDialog = new Views.FinalReviewDialog(task)
                    {
                        XamlRoot = _xamlRoot
                    };

                    if (await finalDialog.ShowAsync() == ContentDialogResult.Primary)
                        tcs.SetResult(finalDialog.Result);
                    else
                        tcs.SetResult(null);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowFinalReview Error: {ex.Message}");
                    tcs.SetResult(null);
                }
            });
            return await tcs.Task;
        }

        public async Task<bool> AskExportWordAsync(string taskTitle)
        {
            if (_xamlRoot == null) return false;

            var tcs = new TaskCompletionSource<bool>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    ContentDialog dialog = new()
                    {
                        Title = "Xuất báo cáo",
                        Content = "Bạn có muốn xuất báo cáo Mẫu 01D không?",
                        PrimaryButtonText = "Có",
                        CloseButtonText = "Không",
                        DefaultButton = ContentDialogButton.Primary,
                        XamlRoot = _xamlRoot
                    };
                    var result = await dialog.ShowAsync();
                    tcs.SetResult(result == ContentDialogResult.Primary);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] AskExportWord Error: {ex.Message}");
                    tcs.SetResult(false);
                }
            });
            return await tcs.Task;
        }

        public async Task OpenFileAsync(string path)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DialogService] OpenFile Error: {ex.Message}");
            }
            await Task.CompletedTask;
        }

        public async Task OpenFolderAsync(string path)
        {
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", path);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DialogService] OpenFolder Error: {ex.Message}");
            }
            await Task.CompletedTask;
        }

        public async Task RevealFileInExplorerAsync(string path)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{path}\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DialogService] RevealFile Error: {ex.Message}");
            }
            await Task.CompletedTask;
        }
    }
}
