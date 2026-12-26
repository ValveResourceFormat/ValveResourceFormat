using Microsoft.Extensions.Logging;

namespace ValveResourceFormat.App.Files;

internal sealed class GuiLoggerAdapter : ILogger
{
    private readonly string CategoryName;

    public GuiLoggerAdapter(string categoryName)
    {
        CategoryName = categoryName;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var message = formatter(state, exception);

        if (exception != null)
        {
            message = $"{message}\n{exception}";
        }

        switch (logLevel)
        {
            case LogLevel.Trace:
            case LogLevel.Debug:
                UI.Base.Log.Debug(CategoryName, message);
                break;

            case LogLevel.Information:
                UI.Base.Log.Info(CategoryName, message);
                break;

            case LogLevel.Warning:
                UI.Base.Log.Warn(CategoryName, message);
                break;

            case LogLevel.Error:
            case LogLevel.Critical:
                UI.Base.Log.Error(CategoryName, message);
                break;

            case LogLevel.None:
                break;
        }
    }
}
