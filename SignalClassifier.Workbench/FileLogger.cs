using System.IO;
using System.Text;
using NAudio.Wave;

namespace SignalClassifier.Workbench;

/// <summary>
/// File-based logger for capturing telemetry and diagnostic information.
/// Special focus on troubleshooting garbled/choppy audio issues in captured WAV files.
/// </summary>
public static class FileLogger
{
    private static readonly string LogDirectory;
    private static string CurrentLogFile = string.Empty;
    private static readonly object LockObject = new();
    private static DateTime _lastLogRotation;
    private static int _logEntryCount = 0;

    static FileLogger()
    {
        try
        {
            LogDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
            Directory.CreateDirectory(LogDirectory);
            
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            CurrentLogFile = Path.Combine(LogDirectory, $"App_{timestamp}.log");
            _lastLogRotation = DateTime.Now;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to initialize file logger: {ex.Message}");
        }
    }

    /// <summary>
    /// Logs a message to both console and file.
    /// </summary>
    public static void Log(string message, LogLevel level = LogLevel.Info)
    {
        lock (LockObject)
        {
            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var logEntry = $"[{timestamp}] [{level}] {message}";
            
            // Write to file
            try
            {
                File.AppendAllText(CurrentLogFile, logEntry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write to log file: {ex.Message}");
            }

            // Also output to console for immediate feedback
            Console.WriteLine(logEntry);
        }

        _logEntryCount++;
        
        // Rotate logs every 1000 entries or hourly
        if (_logEntryCount % 1000 == 0 || (DateTime.Now - _lastLogRotation).TotalHours >= 1)
        {
            RotateLog();
        }
    }

    /// <summary>
    /// Logs telemetry data for troubleshooting garbled audio.
    /// </summary>
    public static void LogTelemetry(string category, string metric, double value, string unit = "")
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        var logEntry = $"[TELEMETRY] [{timestamp}] Category={category}, Metric={metric}, Value={value:F4} {unit}";
        
        lock (LockObject)
        {
            try
            {
                File.AppendAllText(CurrentLogFile, logEntry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write telemetry: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Logs detailed capture diagnostics for troubleshooting garbled audio.
    /// </summary>
    public static void LogCaptureDiagnostics(
        string deviceName,
        int sampleRate,
        int bitDepth,
        int channels,
        WaveFormatEncoding encoding,
        long totalSamplesCaptured,
        long totalSamplesWritten,
        int discontinuityCount,
        int silentBufferCount,
        double captureDurationSeconds)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        
        var logEntry = $@"[CAPTURE_DIAGNOSTICS] [{timestamp}]
  Device: {deviceName}
  Sample Rate: {sampleRate} Hz
  Bit Depth: {bitDepth} bits
  Channels: {channels}
  Encoding: {encoding}
  Total Samples Captured: {totalSamplesCaptured:N0}
  Total Samples Written: {totalSamplesWritten:N0}
  Discontinuity Events: {discontinuityCount}
  Silent Buffers: {silentBufferCount}
  Capture Duration: {captureDurationSeconds:F2} seconds
  Samples/sec Rate: {(totalSamplesCaptured / captureDurationSeconds):N0}/s
  Write Efficiency: {(100.0 * totalSamplesWritten / Math.Max(totalSamplesCaptured, 1)):F2}%";

        lock (LockObject)
        {
            try
            {
                File.AppendAllText(CurrentLogFile, logEntry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write diagnostics: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Logs format compatibility analysis for troubleshooting garbled audio.
    /// </summary>
    public static void LogFormatAnalysis(string captureFormat, string writerFormat, bool needsConversion, string reason)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        
        var logEntry = $"[FORMAT_ANALYSIS] [{timestamp}] Capture Format: {captureFormat}, Writer Format: {writerFormat}, Needs Conversion: {needsConversion}, Reason: {reason}";

        lock (LockObject)
        {
            try
            {
                File.AppendAllText(CurrentLogFile, logEntry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write format analysis: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Logs buffer quality metrics for troubleshooting choppy audio.
    /// </summary>
    public static void LogBufferQuality(
        int eventNumber,
        long samplesInBuffer,
        double signalLevelPercent,
        bool isSilent,
        bool hasDiscontinuity,
        bool hasOverflow)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        
        var logEntry = $"[BUFFER_QUALITY] [{timestamp}] Event #{eventNumber}, Samples: {samplesInBuffer:N0}, Signal Level: {signalLevelPercent:F1}%, Silent: {isSilent}, Discontinuity: {hasDiscontinuity}, Overflow: {hasOverflow}";

        lock (LockObject)
        {
            try
            {
                File.AppendAllText(CurrentLogFile, logEntry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write buffer quality: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Logs error details with stack trace for troubleshooting.
    /// </summary>
    public static void LogError(string message, Exception ex)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        
        var logEntry = $"[ERROR] [{timestamp}] {message}";
        if (ex != null)
        {
            logEntry += Environment.NewLine + $"  Type: {ex.GetType().Name}";
            logEntry += Environment.NewLine + $"  Message: {ex.Message}";
            if (ex.InnerException != null)
            {
                logEntry += Environment.NewLine + $"  Inner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}";
            }
            logEntry += Environment.NewLine + $"  Stack:\n{ex.StackTrace}";
        }

        lock (LockObject)
        {
            try
            {
                File.AppendAllText(CurrentLogFile, logEntry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex2)
            {
                Console.WriteLine($"Failed to write error: {ex2.Message}");
            }
        }
    }

    /// <summary>
    /// Rotates the log file when size or time limits are reached.
    /// </summary>
    private static void RotateLog()
    {
        try
        {
            var oldLogFile = CurrentLogFile;
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var newLogFile = Path.Combine(LogDirectory, $"App_{timestamp}.log");
            
            // Rename current log with rotation timestamp
            if (File.Exists(oldLogFile))
            {
                File.Move(oldLogFile, oldLogFile + $".{DateTime.Now:HHmmss}", true);
            }
            
            CurrentLogFile = newLogFile;
            _lastLogRotation = DateTime.Now;
            _logEntryCount = 0;
            
            Log($"Log rotated from {oldLogFile} to {newLogFile}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to rotate log: {ex.Message}");
        }
    }

    /// <summary>
    /// Gets the path to the current log file.
    /// </summary>
    public static string GetLogFilePath()
    {
        return CurrentLogFile;
    }

    /// <summary>
    /// Lists all available log files in the log directory.
    /// </summary>
    public static string[] GetAvailableLogFiles()
    {
        try
        {
            if (Directory.Exists(LogDirectory))
            {
                return Directory.GetFiles(LogDirectory, "App_*.log")
                    .OrderByDescending(f => File.GetLastWriteTime(f))
                    .ToArray();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to list log files: {ex.Message}");
        }
        return Array.Empty<string>();
    }

    public enum LogLevel
    {
        Info,
        Warning,
        Error,
        Debug,
        Telemetry
    }
}
