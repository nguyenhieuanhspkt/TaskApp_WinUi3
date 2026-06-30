using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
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
        private static readonly string[] PythonNames = { "python", "python3", "py" };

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
        public string ServerUrl => $"http://{GetLanIp()}:{(_port > 0 ? _port : ConfigLoader.ApiPort)}";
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
            _port = port > 0 ? port : ConfigLoader.ApiPort;

            WriteLog($"Yêu cầu khởi động LAN Server. Root: {_rootFolder}, Port: {_port}");

            if (IsRunning)
            {
                WriteLog("Server đã chạy từ trước, bỏ qua.");
                return;
            }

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
                    string err = $"Không tìm thấy file kịch bản transfer_server.py tại: {scriptPath}";
                    WriteLog(err);
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] {err}");
                    LastError = err;
                    return;
                }

                WriteLog($"Tìm thấy transfer_server.py tại: {scriptPath}");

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
                            WriteLog($"Phát hiện trình biên dịch Python hợp lệ: {name} (Phiên bản: {output.Trim()})");
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        WriteLog($"Thử lệnh Python '{name}' không thành công: {ex.Message}");
                    }
                }

                if (pythonExe == null)
                {
                    string err = "Không tìm thấy trình biên dịch Python hợp lệ trên hệ thống (Yêu cầu cài đặt Python và thiết lập biến môi trường PATH).";
                    WriteLog(err);
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] {err}");
                    LastError = err;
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
                        WriteLog($"[Python STDOUT] {e.Data}");
                        System.Diagnostics.Debug.WriteLine($"[Python stdout] {e.Data}");
                    }
                };
                _serverProcess.ErrorDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        WriteLog($"[Python STDERR] {e.Data}");
                        System.Diagnostics.Debug.WriteLine($"[Python stderr] {e.Data}");
                    }
                };

                WriteLog($"Bắt đầu khởi chạy tiến trình Python: {pythonExe} \"{scriptPath}\"");
                bool started = _serverProcess.Start();
                
                if (!started)
                {
                    string err = "Không thể khởi động tiến trình Process.Start() trả về false.";
                    WriteLog(err);
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] {err}");
                    LastError = err;
                    return;
                }

                SetJobKillOnClose(_serverProcess);

                WriteLog($"Khởi chạy thành công tiến trình Python. PID: {_serverProcess.Id}");
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Python start={started} PID={_serverProcess.Id} HasExited={_serverProcess.HasExited}");

                _serverProcess.BeginOutputReadLine();
                _serverProcess.BeginErrorReadLine();

                if (_serverProcess.HasExited)
                {
                    string err = $"Tiến trình Python thoát ngay lập tức sau khi khởi chạy. Mã lỗi (ExitCode): {_serverProcess.ExitCode}";
                    WriteLog(err);
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] {err}");
                    LastError = err;
                    return;
                }

                // Health-check: đợi TCP port LISTENING tối đa 10 giây
                WriteLog($"Bắt đầu kiểm tra cổng mạng TCP {_port} (chờ tối đa 10 giây)...");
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
                    WriteLog($"Cổng TCP {_port} đã đi vào trạng thái lắng nghe (LISTENING).");
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] TCP port {_port} is LISTENING");
                    ServerReady?.Invoke();
                    
                    // Xác nhận HTTP sau khi TCP đã OK
                    try
                    {
                        using var httpClient = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                        var response = await httpClient.GetAsync($"http://127.0.0.1:{_port}/transfer");
                        string httpMsg = $"Kiểm tra HTTP Healthcheck tới http://127.0.0.1:{_port}/transfer thành công. Trạng thái phản hồi: {response.StatusCode}";
                        WriteLog(httpMsg);
                        System.Diagnostics.Debug.WriteLine($"[LanTransferService] {httpMsg}");
                    }
                    catch (Exception ex)
                    {
                        string httpErr = $"Kiểm tra HTTP Healthcheck thất bại: {ex.Message}";
                        WriteLog(httpErr);
                        System.Diagnostics.Debug.WriteLine($"[LanTransferService] {httpErr}");
                    }
                }
                else
                {
                    string err = $"Cổng mạng TCP {_port} không bao giờ chuyển sang trạng thái lắng nghe trong vòng 10 giây.";
                    WriteLog(err);
                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] {err}");
                    LastError = err;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                WriteLog($"Lỗi ngoại lệ trong quá trình khởi động LAN Server: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi khởi động server: {ex.Message}");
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
            WriteLog($"Bắt đầu quét cổng {port} để giải phóng tiến trình cũ...");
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
                                if (proc.ProcessName.Contains("python", StringComparison.OrdinalIgnoreCase) || 
                                    proc.ProcessName.Equals("py", StringComparison.OrdinalIgnoreCase))
                                {
                                    WriteLog($"Phát hiện Zombie Process PID={pid} ({proc.ProcessName}) chiếm dụng cổng {port}. Đang thực hiện tắt...");
                                    System.Diagnostics.Debug.WriteLine($"[LanTransferService] Killing zombie process {pid} on port {port}");
                                    proc.Kill();
                                    proc.WaitForExit(1000);
                                    WriteLog($"Đã tắt tiến trình {pid} thành công.");
                                }
                                else
                                {
                                    WriteLog($"Phát hiện tiến trình khác PID={pid} ({proc.ProcessName}) đang nghe trên cổng {port}. Không can thiệp.");
                                }
                            }
                            catch (Exception ex)
                            {
                                WriteLog($"Không thể truy vấn hoặc tắt tiến trình PID={pid}: {ex.Message}");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                WriteLog($"Lỗi dọn dẹp port {port}: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi dọn dẹp port {port}: {ex.Message}");
            }
        }
        
        // ─── Windows Job Object — auto-kill child on parent crash ──────────────
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoType,
            ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll")]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public long Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;
        private const int JobObjectExtendedLimitInformation = 9;

        private static void SetJobKillOnClose(Process process)
        {
            try
            {
                IntPtr job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero)
                    return;

                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;

                uint size = (uint)Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref info, size))
                    return;

                if (!AssignProcessToJobObject(job, process.Handle))
                    return;
            }
            catch
            {
                // best effort — không throw nếu Job Object không khả dụng
            }
        }
    }
}
