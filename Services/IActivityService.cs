using System.Collections.Generic;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public interface IActivityService
    {
        Task<(List<ActivityModel> Activities, bool IsOffline)> GetRecentActivitiesAsync(
            string hostBaseUrl, 
            ApiMode mode, 
            GraphApiService? graphApiService = null);

        Task<List<ActivityModel>> GetLocalActivitiesAsync(List<TaskItem> tasks);
    }
}
