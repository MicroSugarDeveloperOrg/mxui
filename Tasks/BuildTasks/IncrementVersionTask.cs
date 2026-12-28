using Microsoft.Build.Framework;

namespace BuildTasks;

public class IncrementVersionTask : Microsoft.Build.Utilities.Task
{
    [Required]
    public string CurrentVersion { get; set; } = "1.0.0.1";

    [Output]
    public string NewVersion { get; set; } = string.Empty;

    public override bool Execute()
    {
        //Log.LogError($"{CurrentVersion}");
        try
        {
            var parts = CurrentVersion.Split('.');
            if (parts.Length != 4)
            {
                Log.LogError("版本号格式不正确，需要 4 段 (如 1.0.0.1)");
                return false;
            }

            var buildNumber = int.Parse(parts[3]) + 1;
            NewVersion = $"{parts[0]}.{parts[1]}.{parts[2]}.{buildNumber}";

            Log.LogMessage($"版本更新: {CurrentVersion} -> {NewVersion}");
            return true;
        }
        catch (Exception ex)
        {
            Log.LogErrorFromException(ex);
            return false;
        }
    }
}
