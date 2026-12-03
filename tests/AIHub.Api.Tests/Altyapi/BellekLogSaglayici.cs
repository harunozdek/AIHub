using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace AIHub.Api.Tests.Altyapi;

/// <summary>Süreç loglarını bellekte toplar: şifre sızıntısı ve hata kaydı iddiaları için (Spec 0019 R-10, Spec 0020 R-4, R-11).</summary>
public sealed class BellekLogSaglayici : ILoggerProvider
{
    public ConcurrentQueue<string> Satirlar { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Kaydedici(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Kaydedici(BellekLogSaglayici saglayici, string kategori) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            saglayici.Satirlar.Enqueue($"{logLevel} {kategori} {formatter(state, exception)} {exception}");
    }
}
