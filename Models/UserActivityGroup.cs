using System.Collections.ObjectModel;

namespace TaskApp_WinUI3.Models
{
    public class UserActivityGroup : ObservableCollection<ActivityModel>
    {
        public string Key { get; set; } = string.Empty;
        public string UserAvatar { get; set; } = string.Empty;
        public int ActivityCount => Count;
        public string ActivityCountDisplay => $"{Count} hoạt động";
    }
}
