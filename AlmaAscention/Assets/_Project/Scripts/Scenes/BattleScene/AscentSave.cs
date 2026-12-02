using System;
using System.IO;
using UnityEngine;

/// <summary>One local checkpoint for the current climb.</summary>
public static class AscentSave
{
    private static string filePath;
    private static string FilePath => filePath ??= Path.Combine(Application.persistentDataPath, "ascent-run.json");
    private static AscentRun pendingContinue;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() => pendingContinue = null;

    public static void BeginContinue(AscentRun run) => pendingContinue = run;

    public static AscentRun TakeContinue()
    {
        var run = pendingContinue;
        pendingContinue = null;
        return run;
    }

    public static bool TryLoad(out AscentRun run)
    {
        run = null;
        try
        {
            string json = File.ReadAllText(FilePath);
            var checkpoint = JsonUtility.FromJson<AscentCheckpoint>(json);
            if (AscentRun.TryRestore(checkpoint, new System.Random(), out run)) return true;
            Debug.LogWarning("등반 저장을 불러올 수 없습니다. 저장 형식이나 참조하는 게임 데이터를 확인하세요.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
        {
            Debug.LogWarning($"등반 저장을 불러올 수 없습니다. {e.Message}");
        }
        return false;
    }

    public static bool TrySave(AscentRun run)
    {
        if (run.State == AscentState.Cleared || run.State == AscentState.Defeated)
            return Clear();

        return TrySave(run.CaptureCheckpoint());
    }

    public static bool TrySave(AscentCheckpoint checkpoint)
    {
        string path = FilePath;
        string temporary = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Replace only after the complete checkpoint has been written and flushed.
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file))
            {
                writer.Write(JsonUtility.ToJson(checkpoint));
                writer.Flush();
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
        {
            Debug.LogWarning($"등반 기록을 저장할 수 없습니다. {e.Message}");
            return false;
        }
    }

    public static bool Clear()
    {
        try
        {
            File.Delete(FilePath);
            pendingContinue = null;
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            pendingContinue = null;
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Debug.LogWarning($"등반 저장을 지울 수 없습니다. {e.Message}");
            return false;
        }
    }
}
