namespace FareLang.Services;

public sealed class FareDraftConflictException(Exception? cause = null)
    : InvalidOperationException("The fare matrix draft changed since it was opened.", cause);
