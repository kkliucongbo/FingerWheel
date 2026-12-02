using System.Security.Cryptography;
using System.Text;

namespace WheelMenu;

internal sealed class WheelSettingsStore
{
    private const string FileName = "settings.json";
    private readonly string portablePath;
    private readonly string legacyPath;
    private readonly string userPath;
    private string activePath;

    public WheelSettingsStore() : this(AppContext.BaseDirectory,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FingerWheel"))
    {
    }

    internal WheelSettingsStore(string executableDirectory, string profileDirectory)
    {
        string directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(executableDirectory));
        bool installed = IsUnder(directory, Environment.SpecialFolder.ProgramFiles) ||
            IsUnder(directory, Environment.SpecialFolder.ProgramFilesX86);
        portablePath = Path.Combine(directory, FileName);
        legacyPath = Path.Combine(profileDirectory, FileName);
        if (installed)
        {
            userPath = Path.Combine(profileDirectory, "Installed", FileName);
        }
        else
        {
            string directoryId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory.ToUpperInvariant())));
            userPath = Path.Combine(profileDirectory, "ReadOnly", directoryId, FileName);
        }
        activePath = installed || File.Exists(userPath) ? userPath : portablePath;
    }

    public WheelSettings Load(out bool firstRun, out string? creationError)
    {
        firstRun = false;
        creationError = null;
        if (File.Exists(activePath))
            return WheelSettings.FromJson(File.ReadAllText(activePath));

        string? seed = File.Exists(portablePath) ? File.ReadAllText(portablePath) :
            File.Exists(legacyPath) ? File.ReadAllText(legacyPath) : null;
        firstRun = seed is null;
        var settings = seed is null ? WheelSettings.Default() : WheelSettings.FromJson(seed);
        try
        {
            Write(seed ?? settings.ToJson(), overwrite: false);
        }
        catch (IOException) when (File.Exists(activePath))
        {
            firstRun = false;
            return WheelSettings.FromJson(File.ReadAllText(activePath));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            creationError = error.Message;
        }
        return settings;
    }

    public void Save(WheelSettings settings) => Write(settings.ToJson(), overwrite: true);

    private void Write(string json, bool overwrite)
    {
        try
        {
            WriteAtomically(activePath, json, overwrite);
        }
        catch (Exception error) when (activePath == portablePath && IsWriteDenied(error))
        {
            activePath = userPath;
            WriteAtomically(activePath, json, overwrite);
        }
    }

    private static bool IsWriteDenied(Exception error) =>
        error is UnauthorizedAccessException || error is IOException && (error.HResult & 0xffff) == 19;

    private static bool IsUnder(string directory, Environment.SpecialFolder folder)
    {
        string root = Environment.GetFolderPath(folder);
        if (root.Length == 0)
            return false;
        root = Path.TrimEndingDirectorySeparator(root);
        return directory.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            directory.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static void WriteAtomically(string path, string json, bool overwrite)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }
}
