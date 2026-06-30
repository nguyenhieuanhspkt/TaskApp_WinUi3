using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using TaskApp_WinUI3.Helpers;

namespace TaskApp_WinUI3.Services
{
    public class LanTransferService
    {
        private Process? _serverProcess;
        private string _rootFolder = string.Empty;
        private int _port;
        public const int DefaultTransferPort = 9876;

        private static readonly string ServiceLogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TaskApp", "lan_service.log");

        private static void WriteLog(string message)
        {
            try
            {
                string? dir = Path.GetDirectoryName(ServiceLogPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.AppendAllText(ServiceLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
            catch { }
        }

        public bool IsRunning => _serverProcess != null && !_serverProcess.HasExited;
        public string ServerUrl => $"http://{GetLanIp()}:{(_port > 0 ? _port : DefaultTransferPort)}";
        public event Action? ServerReady;
        public string? LastError { get; private set; }

        public bool IsTcpListening()
        {
            try
            {
                var properties = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
                var listeners = properties.GetActiveTcpListeners();
                return listeners.Any(ep => ep.Port == _port);
            }
            catch { return false; }
        }

        public async Task StartAsync(string rootFolder, int port = 0)
        {
            _rootFolder = rootFolder;
            _port = port > 0 ? port : DefaultTransferPort;

            WriteLog($"Yêu cầu khởi động LAN Server. Root: {_rootFolder}, Port: {_port}");

            if (IsRunning)
            {
                WriteLog("Server đã chạy từ trước, bỏ qua.");
                return;
            }

            try
            {
                string exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfer_server.exe");

                if (!File.Exists(exePath))
                {
                    exePath = Path.Combine(Directory.GetCurrentDirectory(), "transfer_server.exe");
                }

                if (!File.Exists(exePath))
                {
                    string err = $"Không tìm thấy transfer_server.exe tại: {exePath}";
                    WriteLog(err);
                    LastError = err;
                    return;
                }

                WriteLog($"Tìm thấy transfer_server.exe tại: {exePath}");

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    Environment =
                    {
                        ["TRANSFER_ROOT"] = _rootFolder,
                        ["TRANSFER_PORT"] = _port.ToString(),
                        ["TRANSFER_YEAR"] = DateTime.Now.Year.ToString(),
                        ["TRANSFER_USER"] = Helpers.ConfigLoader.CurrentUser,
                        ["PYTHONIOENCODING"] = "utf-8"
                    }
                };

                _serverProcess = new Process { StartInfo = psi };
                _serverProcess.OutputDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        WriteLog($"[EXE STDOUT] {e.Data}");
                        System.Diagnostics.Debug.WriteLine($"[transfer_server stdout] {e.Data}");
                    }
                };
                _serverProcess.ErrorDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        WriteLog($"[EXE STDERR] {e.Data}");
                        System.Diagnostics.Debug.WriteLine($"[transfer_server stderr] {e.Data}");
                    }
                };

                WriteLog($"Bắt đầu khởi chạy tiến trình: {exePath}");
                bool started = _serverProcess.Start();

                if (!started)
                {
                    string err = "Không thể khởi động tiến trình.";
                    WriteLog(err);
                    LastError = err;
                    return;
                }

                WriteLog($"Khởi chạy thành công. PID: {_serverProcess.Id}");
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Start={started} PID={_serverProcess.Id}");

                _serverProcess.BeginOutputReadLine();
                _serverProcess.BeginErrorReadLine();

                if (_serverProcess.HasExited)
                {
                    string err = $"Tiến trình thoát ngay lập tức. ExitCode: {_serverProcess.ExitCode}";
                    WriteLog(err);
                    LastError = err;
                    return;
                }

                // Health-check: đợi TCP port LISTENING tối đa 10 giây
                WriteLog($"Bắt đầu kiểm tra cổng TCP {_port} (chờ tối đa 10 giây)...");
                var succeeded = false;
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!cts.IsCancellationRequested && !succeeded)
                {
                    try
                    {
                        var properties = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
                        var listeners = properties.GetActiveTcpListeners();
                        succeeded = listeners.Any(ep => ep.Port == _port);
                    }
                    catch { }

                    if (!succeeded)
                        await Task.Delay(300, CancellationToken.None);
                }

                if (succeeded)
                {
                    WriteLog($"Cổng TCP {_port} đã LISTENING.");
                    ServerReady?.Invoke();

                    try
                    {
                        using var httpClient = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                        var response = await httpClient.GetAsync($"http://127.0.0.1:{_port}/transfer");
                        WriteLog($"HTTP healthcheck OK: {response.StatusCode}");
                    }
                    catch (Exception ex)
                    {
                        WriteLog($"HTTP healthcheck thất bại (không ảnh hưởng): {ex.Message}");
                    }
                }
                else
                {
                    string err = $"Cổng TCP {_port} không LISTENING sau 10 giây.";
                    WriteLog(err);
                    LastError = err;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                WriteLog($"Lỗi khởi động: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi: {ex.Message}");
            }
        }

        public async Task RestartAsync()
        {
            System.Diagnostics.Debug.WriteLine("[LanTransferService] Restarting...");
            Stop();
            await Task.Delay(500);
            LastError = null;
            await StartAsync(_rootFolder, _port);
        }

        public void Stop()
        {
            if (_serverProcess != null && !_serverProcess.HasExited)
            {
                try
                {
                    _serverProcess.Kill();
                    _serverProcess.WaitForExit(2000);
                    _serverProcess.Dispose();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi dừng: {ex.Message}");
                }
                finally
                {
                    _serverProcess = null;
                }
            }
        }

        public string BuildTransferLink(string folderName)
        {
            string encoded = Uri.EscapeDataString(folderName ?? "Thư mục chung");
            return $"{ServerUrl}/transfer?folder={encoded}";
        }

        public static string GetLanIp()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
                socket.Connect("8.8.8.8", 1);
                var ep = socket.LocalEndPoint as IPEndPoint;
                return ep?.Address.ToString() ?? "127.0.0.1";
            }
            catch
            {
                return "127.0.0.1";
            }
        }

        public void UpdateRootFolder(string rootFolder)
        {
            _rootFolder = rootFolder;
        }
    }
}
