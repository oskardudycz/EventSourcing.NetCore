namespace MeetingsManagement.Meetings.Messaging;

public record MeetingCreated(
    Guid MeetingId,
    string Name,
    DateTime Created
);
