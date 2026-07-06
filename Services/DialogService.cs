using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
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

        public async Task<StorageFile?> PickFileAsync(string fileTypeFilter, string? initialFolderPath = null)
        {
            if (_xamlRoot == null) return null;

            var tcs = new TaskCompletionSource<StorageFile?>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(initialFolderPath) && Directory.Exists(initialFolderPath))
                    {
                        var fileName = OpenFileNameDialog(_windowHandle, initialFolderPath, fileTypeFilter);
                        if (fileName != null)
                        {
                            var file = await StorageFile.GetFileFromPathAsync(fileName);
                            tcs.SetResult(file);
                        }
                        else
                        {
                            tcs.SetResult(null);
                        }
                    }
                    else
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
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] PickFile Error: {ex.Message}");
                    tcs.SetResult(null);
                }
            });
            return await tcs.Task;
        }

        private static string? OpenFileNameDialog(IntPtr owner, string initialFolder, string fileTypeFilter)
        {
            var ofn = new OpenFileName();
            ofn.lStructSize = Marshal.SizeOf<OpenFileName>();
            ofn.hwndOwner = owner;
            ofn.lpstrFilter = "PDF Files (*.pdf)\0*.pdf\0All Files (*.*)\0*.*\0";
            ofn.lpstrFile = new string('\0', 2048);
            ofn.nMaxFile = ofn.lpstrFile.Length;
            ofn.lpstrInitialDir = initialFolder;
            ofn.lpstrTitle = "Chọn file PDF";
            ofn.Flags = 0x00080000 | 0x00001000 | 0x00000008;
            ofn.nFilterIndex = 1;

            if (GetOpenFileNameW(ofn))
            {
                return ofn.lpstrFile.Substring(0, ofn.lpstrFile.IndexOf('\0'));
            }
            return null;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetOpenFileNameW([In, Out] OpenFileName ofn);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct OpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrFilter;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrFile;
            public int nMaxFile;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrFileTitle;
            public int nMaxFileTitle;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrInitialDir;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpstrTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int flagsEx;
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

        public IntPtr WindowHandle => _windowHandle;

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

        public async Task<TaskItem?> ShowEditTaskDialogAsync(TaskItem task)
        {
            if (_xamlRoot == null) return null;

            var tcs = new TaskCompletionSource<TaskItem?>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var titleBox = new TextBox { Header = "Tiêu đề", Text = task.Title };
                    var groupIdBox = new TextBox { Header = "Mã nhóm", Text = task.GroupId };
                    
                    var categoryBox = new ComboBox
                    {
                        Header = "Loại task",
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    categoryBox.Items.Add("Dự toán");
                    categoryBox.Items.Add("Đấu thầu");
                    categoryBox.Items.Add("Thẩm tra");
                    categoryBox.Items.Add("Khác");

                    string displayCat = task.Category switch
                    {
                        "du_toan" => "Dự toán",
                        "dau_thau" => "Đấu thầu",
                        "tham_tra" => "Thẩm tra",
                        _ => "Khác"
                    };
                    
                    for (int i = 0; i < categoryBox.Items.Count; i++)
                    {
                        if ((string)categoryBox.Items[i] == displayCat)
                        {
                            categoryBox.SelectedIndex = i;
                            break;
                        }
                    }

                    var deadlinePicker = new CalendarDatePicker
                    {
                        Header = "Hạn xử lý",
                        PlaceholderText = "dd/MM/yyyy",
                        DateFormat = "{day.integer}/{month.integer}/{year.full}",
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    if (DateTime.TryParseExact(TaskItem.NormalizeDateFormat(task.Deadline), "dd/MM/yyyy", null, System.Globalization.DateTimeStyles.None, out var parsedDeadline))
                        deadlinePicker.Date = parsedDeadline;

                    var editPanel = new StackPanel { Spacing = 8 };
                    editPanel.Children.Add(titleBox);
                    editPanel.Children.Add(groupIdBox);
                    editPanel.Children.Add(categoryBox);
                    editPanel.Children.Add(deadlinePicker);

                    var editDialog = new ContentDialog
                    {
                        Title = "Chỉnh sửa hồ sơ",
                        PrimaryButtonText = "Lưu",
                        CloseButtonText = "Hủy",
                        DefaultButton = ContentDialogButton.Primary,
                        XamlRoot = _xamlRoot,
                        Content = editPanel
                    };

                    if (await editDialog.ShowAsync() == ContentDialogResult.Primary)
                    {
                        string catDisplay = categoryBox.SelectedItem as string ?? "Khác";
                        string catValue = catDisplay switch
                        {
                            "Dự toán" => "du_toan",
                            "Đấu thầu" => "dau_thau",
                            "Thẩm tra" => "tham_tra",
                            _ => "khac"
                        };

                        var newData = new TaskItem
                        {
                            Title = titleBox.Text,
                            GroupId = groupIdBox.Text,
                            Category = catValue,
                            Deadline = deadlinePicker.Date?.DateTime.ToString("dd/MM/yyyy") ?? ""
                        };
                        tcs.SetResult(newData);
                    }
                    else
                    {
                        tcs.SetResult(null);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowEditTask Error: {ex.Message}");
                    tcs.SetResult(null);
                }
            });

            return await tcs.Task;
        }

        public async Task<ContentDialogResult> ShowDeleteConfirmDialogAsync(TaskItem task, bool isFolderEmpty)
        {
            if (_xamlRoot == null) return ContentDialogResult.None;

            var tcs = new TaskCompletionSource<ContentDialogResult>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    ContentDialog dialog;
                    if (isFolderEmpty)
                    {
                        dialog = new ContentDialog
                        {
                            Title = "Xác nhận xóa hồ sơ",
                            Content = $"Hồ sơ \"{task.Title}\" có thư mục lưu trữ trống.\nBạn muốn xóa hồ sơ và xóa luôn thư mục này?",
                            PrimaryButtonText = "Xóa & Xóa luôn Folder",
                            SecondaryButtonText = "Xóa (Giữ lại Folder)",
                            CloseButtonText = "Hủy",
                            DefaultButton = ContentDialogButton.Primary,
                            XamlRoot = _xamlRoot
                        };
                    }
                    else
                    {
                        dialog = new ContentDialog
                        {
                            Title = "Xác nhận xóa hồ sơ",
                            Content = $"Thư mục lưu trữ của hồ sơ \"{task.Title}\" có chứa tài liệu.\nHệ thống sẽ đổi tên thư mục sang hậu tố '_đã xóa' để bảo vệ tài liệu của bạn.",
                            PrimaryButtonText = "Xóa",
                            CloseButtonText = "Hủy",
                            DefaultButton = ContentDialogButton.Primary,
                            XamlRoot = _xamlRoot
                        };
                    }

                    var result = await dialog.ShowAsync();
                    tcs.SetResult(result);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowDeleteConfirm Error: {ex.Message}");
                    tcs.SetResult(ContentDialogResult.None);
                }
            });

            return await tcs.Task;
        }

        public async Task ShowHistoryDialogAsync(TaskItem task, List<string> history)
        {
            if (_xamlRoot == null) return;

            var tcs = new TaskCompletionSource<bool>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var dialog = new Views.TaskHistoryDialog(task, history)
                    {
                        XamlRoot = _xamlRoot
                    };
                    await dialog.ShowAsync();
                    tcs.SetResult(true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowHistory Error: {ex.Message}");
                    tcs.SetResult(false);
                }
            });
            await tcs.Task;
        }

        public async Task ShowPermissionDialogAsync(TaskItem task)
        {
            if (_xamlRoot == null) return;

            var tcs = new TaskCompletionSource<bool>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var dialog = new Views.PermissionEditorDialog(task, _windowHandle)
                    {
                        XamlRoot = _xamlRoot
                    };
                    await dialog.ShowAsync();
                    tcs.SetResult(true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowPermission Error: {ex.Message}");
                    tcs.SetResult(false);
                }
            });
            await tcs.Task;
        }

        public async Task ShowTransferLinkDialogAsync(string link, string folder, string ip)
        {
            if (_xamlRoot == null) return;

            var tcs = new TaskCompletionSource<bool>();
            _dispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var dialog = new Views.TransferLinkDialog(link, folder, ip)
                    {
                        XamlRoot = _xamlRoot
                    };
                    await dialog.ShowAsync();
                    tcs.SetResult(true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DialogService] ShowTransferLink Error: {ex.Message}");
                    tcs.SetResult(false);
                }
            });
            await tcs.Task;
        }
    }
}
