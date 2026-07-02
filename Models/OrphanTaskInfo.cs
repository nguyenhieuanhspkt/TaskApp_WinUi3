namespace TaskApp_WinUI3.Models
{
    public class OrphanTaskInfo
    {
        public TaskItem Task { get; set; } = null!;
        public string IssueType { get; set; } = "";      // "missing_folder" | "no_access"
        public string IssueLabel { get; set; } = "";
        public string FolderPath { get; set; } = "";
        public string RecycleBinUrl { get; set; } = "";

        // Trạng thái thư mục mồ côi có trống hay không
        public bool IsFolderEmpty { get; set; } = true;

        public Microsoft.UI.Xaml.Visibility RecycleButtonVisibility => 
            (IssueType == "missing_folder") ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        public Microsoft.UI.Xaml.Visibility RecreateButtonVisibility => 
            (IssueType == "missing_folder") ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        public Microsoft.UI.Xaml.Visibility DeleteFolderButtonVisibility => 
            (IssueType == "orphan_folder" && IsFolderEmpty) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

        public Microsoft.UI.Xaml.Visibility RecreateTaskButtonVisibility => 
            (IssueType == "orphan_folder" && !IsFolderEmpty) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    }
}
