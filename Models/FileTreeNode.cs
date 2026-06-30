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
        public string IconGlyph { get; set; } = "\uE7C3";
        public ObservableCollection<FileTreeNode> Children { get; set; } = new();

        public static string GetIconGlyph(string name, bool isFolder)
        {
            if (isFolder) return "\uE8B7";

            string ext = System.IO.Path.GetExtension(name)?.ToLowerInvariant() ?? "";
            return ext switch
            {
                ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".tiff" or ".webp" => "\uEB9F",
                ".pdf" => "\uE940",
                ".doc" or ".docx" or ".rtf" => "\uE8A5",
                ".xls" or ".xlsx" or ".csv" => "\uEC39",
                ".ppt" or ".pptx" => "\uE8A5",
                ".dwg" or ".dxf" => "\uE943",
                ".zip" or ".rar" or ".7z" or ".tar" or ".gz" => "\uE9C5",
                ".txt" or ".log" => "\uE8A5",
                ".exe" or ".msi" or ".bat" => "\uE950",
                _ => "\uE7C3",
            };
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
