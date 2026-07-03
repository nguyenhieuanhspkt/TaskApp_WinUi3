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

        public bool IsRunning
        {
            get
            {
                bool running = _serverProcess != null && !_serverProcess.HasExited;
                if (!running && _serverProcess != null)
                {
                    int? code = null;
                    try { code = _serverProcess.ExitCode; } catch { }
                    Debug.WriteLine($"[LanTransferService] Process exited (PID={_serverProcess.Id}, ExitCode={code}) — consider restarting");
                }
                return running;
            }
        }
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

            Debug.WriteLine($"[LanTransferService] === START REQUEST === Root={_rootFolder}, Port={_port}, User={ConfigLoader.CurrentUser}");
            WriteLog($"Yêu cầu khởi động LAN Server. Root: {_rootFolder}, Port: {_port}");

            if (IsRunning)
            {
                Debug.WriteLine($"[LanTransferService] SKIP — server PID={_serverProcess?.Id} already running");
                WriteLog("Server đã chạy từ trước, bỏ qua.");
                return;
            }

            // Dọn dẹp tiến trình Zombie cũ trước khi khởi động
            KillProcessOnPort(_port);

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
                    Debug.WriteLine($"[LanTransferService] FAIL — {err}");
                    WriteLog(err);
                    LastError = err;
                    return;
                }

                Debug.WriteLine($"[LanTransferService] Found exe: {exePath} ({new FileInfo(exePath).Length} bytes)");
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

                Debug.WriteLine($"[LanTransferService] Env: ROOT={_rootFolder}, PORT={_port}, YEAR={DateTime.Now.Year}, USER={ConfigLoader.CurrentUser}");

                _serverProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _serverProcess.OutputDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        Debug.WriteLine($"[transfer_server stdout] {e.Data}");
                        WriteLog($"[EXE STDOUT] {e.Data}");
                    }
                };
                _serverProcess.ErrorDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        Debug.WriteLine($"[transfer_server stderr] {e.Data}");
                        WriteLog($"[EXE STDERR] {e.Data}");
                    }
                };
                _serverProcess.Exited += (s, e) =>
                {
                    int code = -1;
                    try { code = _serverProcess?.ExitCode ?? -1; } catch { }
                    Debug.WriteLine($"[LanTransferService] PROCESS EXITED — PID={(s as Process)?.Id ?? -1}, ExitCode={code}");
                    WriteLog($"Tiến trình đã thoát. ExitCode={code}");
                };

                Debug.WriteLine($"[LanTransferService] Launching: {exePath}");
                WriteLog($"Bắt đầu khởi chạy tiến trình: {exePath}");
                bool started = _serverProcess.Start();

                if (!started)
                {
                    string err = "Không thể khởi động tiến trình.";
                    Debug.WriteLine($"[LanTransferService] FAIL — Start() returned false");
                    WriteLog(err);
                    LastError = err;
                    return;
                }

                Debug.WriteLine($"[LanTransferService] Started OK — PID={_serverProcess.Id}");
                WriteLog($"Khởi chạy thành công. PID: {_serverProcess.Id}");

                // Gán tiến trình vào Job Object để tự động đóng khi ứng dụng chính tắt/crash
                SetJobKillOnClose(_serverProcess);

                _serverProcess.BeginOutputReadLine();
                _serverProcess.BeginErrorReadLine();

                if (_serverProcess.HasExited)
                {
                    string err = $"Tiến trình thoát ngay lập tức. ExitCode: {_serverProcess.ExitCode}";
                    Debug.WriteLine($"[LanTransferService] FAIL — {err}");
                    WriteLog(err);
                    LastError = err;
                    return;
                }

                // Health-check: đợi TCP port LISTENING tối đa 10 giây
                Debug.WriteLine($"[LanTransferService] Health-check: polling TCP port {_port}...");
                WriteLog($"Bắt đầu kiểm tra cổng TCP {_port} (chờ tối đa 10 giây)...");
                var succeeded = false;
                var pollCount = 0;
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!cts.IsCancellationRequested && !succeeded)
                {
                    pollCount++;
                    try
                    {
                        var properties = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
                        var listeners = properties.GetActiveTcpListeners();
                        succeeded = listeners.Any(ep => ep.Port == _port);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[LanTransferService] TCP poll #{pollCount} error: {ex.Message}");
                    }

                    if (!succeeded)
                    {
                        if (pollCount % 5 == 0)
                            Debug.WriteLine($"[LanTransferService] TCP poll #{pollCount}: port {_port} not listening yet...");
                        await Task.Delay(300, CancellationToken.None);
                    }
                }

                if (succeeded)
                {
                    Debug.WriteLine($"[LanTransferService] TCP port {_port} is LISTENING (after {pollCount} polls)");
                    WriteLog($"Cổng TCP {_port} đã LISTENING.");
                    ServerReady?.Invoke();

                    try
                    {
                        Debug.WriteLine($"[LanTransferService] HTTP healthcheck: http://127.0.0.1:{_port}/transfer");
                        using var httpClient = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                        var response = await httpClient.GetAsync($"http://127.0.0.1:{_port}/transfer");
                        Debug.WriteLine($"[LanTransferService] HTTP healthcheck OK: {(int)response.StatusCode} {response.ReasonPhrase}");
                        WriteLog($"HTTP healthcheck OK: {response.StatusCode}");
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[LanTransferService] HTTP healthcheck FAILED (non-fatal): {ex.GetType().Name}: {ex.Message}");
                        WriteLog($"HTTP healthcheck thất bại (không ảnh hưởng): {ex.Message}");
                    }

                    Debug.WriteLine($"[LanTransferService] Server URL: {ServerUrl}");
                }
                else
                {
                    string err = $"Cổng TCP {_port} không LISTENING sau 10 giây ({pollCount} lần poll).";
                    Debug.WriteLine($"[LanTransferService] FAIL — {err}");
                    WriteLog(err);
                    LastError = err;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.WriteLine($"[LanTransferService] EXCEPTION: {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
                WriteLog($"Lỗi khởi động: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
            }
        }

        public async Task RestartAsync()
        {
            Debug.WriteLine("[LanTransferService] === RESTART ===");
            WriteLog("Yêu cầu khởi động lại LAN Server.");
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
                    int pid = _serverProcess.Id;
                    Debug.WriteLine($"[LanTransferService] Stopping PID={pid}...");
                    WriteLog($"Dừng tiến trình PID={pid}.");
                    _serverProcess.Kill();
                    bool exited = _serverProcess.WaitForExit(2000);
                    Debug.WriteLine($"[LanTransferService] Kill sent, WaitForExit={(exited ? "OK" : "TIMEOUT")}");
                    _serverProcess.Dispose();
                    Debug.WriteLine($"[LanTransferService] Process PID={pid} disposed");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[LanTransferService] Stop error: {ex.GetType().Name}: {ex.Message}");
                    WriteLog($"Lỗi dừng: {ex.Message}");
                }
                finally
                {
                    _serverProcess = null;
                }
            }
            else
            {
                Debug.WriteLine("[LanTransferService] Stop: no running process to stop");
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

        // ─── Windows Job Object & Zombie Cleanup ──────────────────────────────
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
                                    proc.ProcessName.Contains("transfer_server", StringComparison.OrdinalIgnoreCase) || 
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
                // best effort
            }
        }
    }
}
