@echo off
chcp 65001 > nul
echo ========================================================
echo   ĐANG BƠM MÃ NGUỒN KHUNG MVVM CHUẨN VÀO DỰ ÁN WINUI 3
echo ========================================================

:: Tự động bốc tên thư mục hiện tại để làm Namespace chuẩn cho hệ thống
for %%I in (.) do set "PROJECT_NAME=%%~nxI"

:: 1. Dựng các thư mục phân lớp
if not exist "Models" mkdir Models
if not exist "ViewModels" mkdir ViewModels
if not exist "Views" mkdir Views
if not exist "Services" mkdir Services

echo [+] Đã đồng bộ các thư mục: Models, ViewModels, Views, Services.
echo [+] Namespace định danh: %PROJECT_NAME%

:: 2. Bơm ruột chuẩn cho tầng Models
(
echo using System;
echo namespace %PROJECT_NAME%.Models
echo {
echo     public class User { public int Id { get; set; } public string Username { get; set; } public string FullName { get; set; } public string Role { get; set; } }
echo }
) > Models\User.cs

(
echo using System;
echo namespace %PROJECT_NAME%.Models
echo {
echo     public class TaskItem { public int Id { get; set; } public string TenGoiThau { get; set; } public string DuAn { get; set; } public string TrangThai { get; set; } public string ThuMucCon { get; set; } }
echo }
) > Models\TaskItem.cs

(
echo using System;
echo namespace %PROJECT_NAME%.Models
echo {
echo     public class TaskComment { public int Id { get; set; } public int TaskId { get; set; } public string NoiDung { get; set; } public DateTime CreatedAt { get; set; } }
echo }
) > Models\TaskComment.cs

:: 3. Bơm ruột chuẩn cho tầng ViewModels (Có liên kết chặt chẽ đến tầng Models)
(
echo using System.ComponentModel;
echo using System.Runtime.CompilerServices;
echo namespace %PROJECT_NAME%.ViewModels
echo {
echo     public class LoginViewModel : INotifyPropertyChanged
echo     {
echo         public event PropertyChangedEventHandler PropertyChanged;
echo         protected void OnPropertyChanged([CallerMemberName] string name = null) =\> PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name^)^);
echo     }
echo }
) > ViewModels\LoginViewModel.cs

(
echo using System.Collections.ObjectModel;
echo using %PROJECT_NAME%.Models;
echo namespace %PROJECT_NAME%.ViewModels
echo {
echo     public class TaskListViewModel
echo     {
echo         public ObservableCollection^<TaskItem^> Tasks { get; set; } = new ObservableCollection^<TaskItem^>(^);
echo     }
echo }
) > ViewModels\TaskListViewModel.cs

(
echo namespace %PROJECT_NAME%.ViewModels
echo {
echo     public class SettingsViewModel { }
echo }
) > ViewModels\SettingsViewModel.cs

:: 4. Bơm ruột chuẩn cho tầng Services (Kết nối FastAPI)
(
echo using System.Net.Http;
echo namespace %PROJECT_NAME%.Services
echo {
echo     public class ApiService
echo     {
echo         private static readonly HttpClient _httpClient = new HttpClient(^);
echo     }
echo }
) > Services\ApiService.cs

echo ========================================================
echo [+] HOÀN THÀNH XUẤT SẮC! Cấu trúc đã được liên kết mã nguồn.
echo Bấm phím bất kỳ để đóng cửa sổ.
pause > nul