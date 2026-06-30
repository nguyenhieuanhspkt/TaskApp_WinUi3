using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using TaskApp_WinUI3.Models;

namespace TaskApp_WinUI3.Services
{
    public class ActivityService : IActivityService
    {
        private readonly HttpClient _httpClient;
        private string? _deltaLink = null;

        public ActivityService()
        {
            _httpClient = new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(5); // timeout 5s for quick offline detection
        }

        public async Task<(List<ActivityModel> Activities, bool IsOffline)> GetRecentActivitiesAsync(
            string hostBaseUrl, 
            ApiMode mode, 
            GraphApiService? graphApiService = null)
        {
            // STANDALONE MODE (No LAN API server)
            if (mode == ApiMode.Standalone || string.IsNullOrEmpty(hostBaseUrl))
            {
                System.Diagnostics.Debug.WriteLine("[ActivityService] Standalone mode detected. Swapping to Microsoft Graph API Cloud channel...");
                
                if (graphApiService == null)
                {
                    System.Diagnostics.Debug.WriteLine("[ActivityService] GraphApiService is null. Cannot query cloud data. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }

                try
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Calling Graph API Delta Query. Current DeltaLink exists: {!string.IsNullOrEmpty(_deltaLink)}");
                    var (cloudActivities, nextDeltaLink) = await graphApiService.GetRecentDriveItemsAsync(_deltaLink);
                    
                    // Save the delta link for incremental sync next time
                    _deltaLink = nextDeltaLink;
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Delta Query succeeded. Items fetched: {cloudActivities.Count}, Next DeltaLink: {nextDeltaLink}");

                    return (cloudActivities, false);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] Exception during Graph API Delta Query: {ex.Message}. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }
            }

            // LAN HOST/CLIENT MODE
            try
            {
                string url = $"{hostBaseUrl.TrimEnd('/')}/api/activities";
                System.Diagnostics.Debug.WriteLine($"[ActivityService] Calling LAN Endpoint: {url}");
                
                var response = await _httpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    var list = await response.Content.ReadFromJsonAsync<List<ActivityModel>>();
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN Response OK. Activities count: {list?.Count ?? 0}");
                    return (list ?? new List<ActivityModel>(), false);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN Server returned error code: {response.StatusCode}. Fallback to Offline.");
                    return (new List<ActivityModel>(), true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ActivityService] LAN connection failed: {ex.Message}. Fallback to Offline.");
                return (new List<ActivityModel>(), true);
            }
        }
    }
}
