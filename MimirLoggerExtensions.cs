using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Configuration;
using System;

public static class MimirLoggerExtensions
{

    /// <summary>
    /// Reads purely from appsettings.json
    /// </summary>
    /// <param name="builder"></param>
    /// <returns></returns>
    public static ILoggingBuilder AddMimirLogger(this ILoggingBuilder builder)
    {
        // This magic line links the [ProviderAlias] in JSON to your Options class
        LoggerProviderOptions.RegisterProviderOptions<MimirLoggerOptions, MimirLoggerProvider>(builder.Services);

        // Register the provider itself
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, MimirLoggerProvider>());

        return builder;
    }

    /// <summary>
    /// Allows you to mix appsettings.json AND code-based overrides 
    /// </summary>
    /// <param name="builder"></param>
    /// <param name="configure"></param>
    /// <returns></returns>
    public static ILoggingBuilder AddMimirLogger(
        this ILoggingBuilder builder,
        Action<MimirLoggerOptions> configure)
    {
        var options = new MimirLoggerOptions();
        configure(options);

        // Use the Services collection so DI owns the lifecycle and calls Dispose()
        builder.Services.AddSingleton<ILoggerProvider>(sp => new MimirLoggerProvider(options));

        return builder;
    }
}