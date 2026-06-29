using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

            // Dọn dẹp tiến trình Zombie cũ trước khi khởi động
            KillProcessOnPort(_port);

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
                        string output = test.StandardOutput.ReadToEnd() + test.StandardError.ReadToEnd();
                        test.WaitForExit(2000);
                        if (test.ExitCode == 0 && output.Contains("Python", StringComparison.OrdinalIgnoreCase))
                        {
                            pythonExe = name;
                            break;
                        }
                    }
                    catch { }
                }

                if (pythonExe == null)
                {
                    System.Diagnostics.Debug.WriteLine("[LanTransferService] Không tìm thấy Python thực tế");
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
                _serverProcess.OutputDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                        System.Diagnostics.Debug.WriteLine($"[Python stdout] {e.Data}");
                };
                _serverProcess.ErrorDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                        System.Diagnostics.Debug.WriteLine($"[Python stderr] {e.Data}");
                };

                bool started = _serverProcess.Start();
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Python start={started} PID={_serverProcess.Id} HasExited={_serverProcess.HasExited}");
                if (!started)
                {
                    System.Diagnostics.Debug.WriteLine("[LanTransferService] Process.Start returned false");
                    return;
                }

                _serverProcess.BeginOutputReadLine();
                _serverProcess.BeginErrorReadLine();

                if (_serverProcess.HasExited)
                {
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] Python exited immediately, ExitCode={_serverProcess.ExitCode}");
                    return;
                }

                // Health-check: đợi TCP port LISTENING tối đa 10 giây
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
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] TCP port {_port} is LISTENING");
                    // Xác nhận HTTP sau khi TCP đã OK
                    try
                    {
                        using var httpClient = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                        var response = await httpClient.GetAsync($"http://127.0.0.1:{_port}/transfer");
                        System.Diagnostics.Debug.WriteLine($"[LanTransferService] HTTP health-check: {response.StatusCode}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[LanTransferService] HTTP health-check failed: {ex.Message}");
                    }
                }
                else
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] TCP port {_port} never entered LISTEN state");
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

        private static void KillProcessOnPort(int port)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c netstat -ano | findstr :{port}",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                if (p == null) return;
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();

                var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 5 && parts[1].EndsWith($":{port}"))
                    {
                        string pidStr = parts[parts.Length - 1];
                        if (int.TryParse(pidStr, out int pid) && pid > 0)
                        {
                            try
                            {
                                using var proc = Process.GetProcessById(pid);
                                if (proc.ProcessName.Contains("python", StringComparison.OrdinalIgnoreCase))
                                {
                                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] Killing zombie process {pid} on port {port}");
                                    proc.Kill();
                                    proc.WaitForExit(1000);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi dọn dẹp port {port}: {ex.Message}");
            }
        }
    }
}
