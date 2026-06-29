using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace TaskApp_WinUI3.Services
{
    public class LanTransferService
    {
        private Process? _serverProcess;
        private string _rootFolder = string.Empty;
        private int _port = 3000;
        private static readonly string[] PythonNames = { "python", "python3", "py" };

        public bool IsRunning => _serverProcess != null && !_serverProcess.HasExited;
        public string ServerUrl => $"http://{GetLanIp()}:{_port}";

        public async Task StartAsync(string rootFolder, int port = 3000)
        {
            _rootFolder = rootFolder;
            _port = port;

            if (IsRunning) return;

            try
            {
                string scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "transfer_server.py");

                if (!File.Exists(scriptPath))
                {
                    scriptPath = Path.Combine(Directory.GetCurrentDirectory(), "transfer_server.py");
                }

                if (!File.Exists(scriptPath))
                {
                    System.Diagnostics.Debug.WriteLine("[LanTransferService] Không tìm thấy transfer_server.py");
                    return;
                }

                string? pythonExe = null;
                foreach (var name in PythonNames)
                {
                    try
                    {
                        using var test = new Process
                        {
                            StartInfo = new ProcessStartInfo
                            {
                                FileName = name,
                                Arguments = "--version",
                                UseShellExecute = false,
                                CreateNoWindow = true,
                                RedirectStandardOutput = true,
                                RedirectStandardError = true
                            }
                        };
                        test.Start();
                        test.WaitForExit(2000);
                        if (test.ExitCode == 0)
                        {
                            pythonExe = name;
                            break;
                        }
                    }
                    catch { }
                }

                if (pythonExe == null)
                {
                    System.Diagnostics.Debug.WriteLine("[LanTransferService] Không tìm thấy Python");
                    return;
                }

                var psi = new ProcessStartInfo
                {
                    FileName = pythonExe,
                    Arguments = $"\"{scriptPath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    Environment =
                    {
                        ["TRANSFER_ROOT"] = _rootFolder,
                        ["TRANSFER_PORT"] = _port.ToString(),
                        ["TRANSFER_YEAR"] = DateTime.Now.Year.ToString()
                    }
                };

                _serverProcess = new Process { StartInfo = psi };
                _serverProcess.Start();

                // Health-check: đợi server tối đa 5 giây
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var healthUrl = $"http://127.0.0.1:{_port}/transfer";
                var succeeded = false;
                while (!cts.IsCancellationRequested && !succeeded)
                {
                    try
                    {
                        using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(1) };
                        var response = await client.GetAsync(healthUrl, cts.Token);
                        succeeded = response.IsSuccessStatusCode;
                    }
                    catch
                    {
                        await Task.Delay(200, cts.Token);
                    }
                }

                if (succeeded)
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] Server ready on port {_port}, root: {_rootFolder}");
                else
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] Server may not be ready on port {_port}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi khởi động server: {ex.Message}");
            }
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
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi dừng server: {ex.Message}");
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
