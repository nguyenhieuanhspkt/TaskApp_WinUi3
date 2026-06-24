using System.Collections.Generic;
using CommunityToolkit.Mvvm.Messaging.Messages;

namespace TaskApp_WinUI3.Messages
{
    public class FoldersUpdatedMessage : ValueChangedMessage<Dictionary<string, string>>
    {
        public FoldersUpdatedMessage(Dictionary<string, string> value) : base(value)
        {
        }
    }
}
