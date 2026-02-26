using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Labmaster.Messages;

public class ExperimentStatusChangedMessage : ValueChangedMessage<string>
{
    public long ExperimentId { get; }
    public string NewStatus { get; }

    public ExperimentStatusChangedMessage(long experimentId, string newStatus) 
        : base(newStatus)
    {
        ExperimentId = experimentId;
        NewStatus = newStatus;
    }
}
