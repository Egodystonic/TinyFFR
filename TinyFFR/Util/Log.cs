// Created on 2026-12-02 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.IO;
using System.Text;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace Egodystonic.TinyFFR;

static class Log {
	static readonly Lock _staticMutationLock = new();
	static readonly Func<string, Exception?, string> _messageFormatter = static (message, _) => message;
	static ILogger? _receiver;
	
	public static ILogger? Receiver {
		get {
			lock (_staticMutationLock) return _receiver;
		}
		set {
			lock (_staticMutationLock) _receiver = value;
		}
	}

	public static void Trace(string message, Exception? exception = null) => EmitMessage(LogLevel.Trace, message, exception);
	public static void Debug(string message, Exception? exception = null) => EmitMessage(LogLevel.Debug, message, exception);
	public static void Info(string message, Exception? exception = null) => EmitMessage(LogLevel.Information, message, exception);
	public static void Warning(string message, Exception? exception = null) => EmitMessage(LogLevel.Warning, message, exception);
	public static void Error(string message, Exception? exception = null) => EmitMessage(LogLevel.Error, message, exception);

	public static bool IsEnabled(LogLevel level) {
		ILogger receiverLocal;
		lock (_staticMutationLock) {
			receiverLocal = _receiver ?? ConsoleLogger.Instance;
		}
		return receiverLocal.IsEnabled(level);
	}

	public static void EmitMessage(LogLevel level, string message, Exception? exception = null) {
		ILogger receiverLocal;
		lock (_staticMutationLock) {
			receiverLocal = _receiver ?? ConsoleLogger.Instance;
		}
		
		if (receiverLocal.IsEnabled(level)) {
			receiverLocal.Log(level, default, message, exception, _messageFormatter);
		}
	}

	sealed class ConsoleLogger : ILogger {
		public static readonly ConsoleLogger Instance = new();

		ConsoleLogger() { }

		public bool IsEnabled(LogLevel logLevel) {
#if DEBUG
			return logLevel != LogLevel.None;
#else
			return logLevel is not (LogLevel.None or LogLevel.Trace);
#endif
		}

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
			if (!IsEnabled(logLevel)) return;
			var writer = logLevel >= LogLevel.Warning ? Console.Error : Console.Out;
			var message = formatter(state, exception);
			writer.WriteLine(exception == null ? message : $"{message} ({exception.GetAllMessages()}){System.Environment.NewLine}{exception}");
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
	}
}
