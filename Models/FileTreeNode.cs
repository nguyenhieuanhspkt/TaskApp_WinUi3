using System;
using System.Collections.ObjectModel;

namespace TaskApp_WinUI3.Models
{
    public class FileTreeNode
    {
        public string Name { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
        public bool IsFolder { get; set; }
        public bool IsLeaf { get; set; }
        public string? Extension { get; set; }
        public long SizeBytes { get; set; }
        public DateTime LastModified { get; set; }
        public string IconPath { get; set; } = "ms-appx:///Assets/file.png";
        public ObservableCollection<FileTreeNode> Children { get; set; } = new();

        public static string GetIconPath(string name, bool isFolder)
        {
            if (isFolder) return "ms-appx:///Assets/folder.png";

            string ext = System.IO.Path.GetExtension(name)?.ToLowerInvariant() ?? "";
            string icon = ext switch
            {
                ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".tiff" or ".webp" => "image",
                ".pdf" => "pdf",
                ".doc" or ".docx" or ".rtf" => "word",
                ".xls" or ".xlsx" or ".csv" => "excel",
                ".ppt" or ".pptx" => "word",
                ".dwg" or ".dxf" => "dwg",
                ".zip" or ".rar" or ".7z" or ".tar" or ".gz" => "zip",
                ".txt" or ".log" => "text",
                ".exe" or ".msi" or ".bat" => "file",
                _ => "file",
            };
            return $"ms-appx:///Assets/{icon}.png";
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
            return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
        }
    }
}
