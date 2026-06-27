using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace TaskApp_WinUI3.Services
{
    public class LanTransferService
    {
        private Process? _serverProcess;
        private string _rootFolder = string.Empty;
        private int _port = 3000;

        public bool IsRunning => _serverProcess != null && !_serverProcess.HasExited;
        public string ServerUrl => $"http://{GetLanIp()}:{_port}";

        public Task StartAsync(string rootFolder, int port = 3000)
        {
            _rootFolder = rootFolder;
            _port = port;

            if (IsRunning) return Task.CompletedTask;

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
                    return Task.CompletedTask;
                }

                var psi = new ProcessStartInfo
                {
                    FileName = "python",
                    Arguments = $"\"{scriptPath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    Environment =
                    {
                        ["TRANSFER_ROOT"] = _rootFolder,
                        ["TRANSFER_PORT"] = _port.ToString()
                    }
                };

                _serverProcess = new Process { StartInfo = psi };
                _serverProcess.Start();

                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Server started on port {_port}, root: {_rootFolder}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[LanTransferService] Lỗi khởi động server: {ex.Message}");
            }

            return Task.CompletedTask;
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
