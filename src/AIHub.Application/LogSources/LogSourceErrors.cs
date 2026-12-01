using AIHub.Domain.Common;

namespace AIHub.Application.LogSources;

public static class LogSourceErrors
{
    public static readonly Error ServiceNameTaken = new("serviceName.taken", "Bu ServiceName zaten bir log kaynağı.", "serviceName");

    public static readonly Error NotFound = new("logSource.notFound", "Log kaynağı bulunamadı.");
}
