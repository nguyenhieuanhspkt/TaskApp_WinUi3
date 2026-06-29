using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TaskApp_WinUI3.Helpers;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class PermissionRequestService
    {
        private readonly string _currentUser;
        private readonly string _filePath;

        public PermissionRequestService(string currentUser)
        {
            _currentUser = currentUser;

            string? userPath = ConfigLoader.GetPathForCurrentUser();
            if (!string.IsNullOrEmpty(userPath))
            {
                string? parent = Path.GetDirectoryName(userPath?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!string.IsNullOrEmpty(parent))
                    _filePath = Path.Combine(parent, "TaskApp", "permission_requests.json");
                else
                    _filePath = Path.Combine(userPath!, "TaskApp", "permission_requests.json");
            }
            else
            {
                _filePath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TaskApp", "permission_requests.json");
            }

            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }

        private List<PermissionRequest> LoadAll()
        {
            try
            {
                if (!File.Exists(_filePath)) return new();
                string json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<List<PermissionRequest>>(json) ?? new();
            }
            catch { return new(); }
        }

        private void SaveAll(List<PermissionRequest> requests)
        {
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(_filePath, JsonSerializer.Serialize(requests, options));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PermissionRequestService] Lỗi ghi file: {ex.Message}");
            }
        }

        public void AddRequest(string taskFolder, int taskYear, bool isPrivate)
        {
            var all = LoadAll();
            all.Add(new PermissionRequest
            {
                TaskFolder = taskFolder,
                TaskYear = taskYear,
                IsPrivate = isPrivate,
                Requester = _currentUser,
                RequestedAt = DateTime.Now,
                Status = "pending"
            });
            SaveAll(all);
        }

        public int GetPendingCount()
        {
            return LoadAll().Count(r => r.Status == "pending");
        }

        public List<PermissionRequest> GetPending()
        {
            return LoadAll().Where(r => r.Status == "pending")
                .OrderByDescending(r => r.RequestedAt)
                .ToList();
        }

        public List<PermissionRequest> GetAll()
        {
            return LoadAll().OrderByDescending(r => r.RequestedAt).ToList();
        }

        public bool Approve(string requestId)
        {
            var all = LoadAll();
            var req = all.FirstOrDefault(r => r.Id == requestId);
            if (req == null || req.Status != "pending") return false;
            req.Status = "approved";
            req.ResolvedBy = _currentUser;
            req.ResolvedAt = DateTime.Now;
            SaveAll(all);
            return true;
        }

        public bool Deny(string requestId)
        {
            var all = LoadAll();
            var req = all.FirstOrDefault(r => r.Id == requestId);
            if (req == null || req.Status != "pending") return false;
            req.Status = "denied";
            req.ResolvedBy = _currentUser;
            req.ResolvedAt = DateTime.Now;
            SaveAll(all);
            return true;
        }
    }
}
