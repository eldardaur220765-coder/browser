using System.IO;
using System.Text.Json;
using NEXORA.Models;

namespace NEXORA.Services;

public sealed class BrowserDataStore
{
    private readonly string _filePath;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public BrowserDataStore(string filePath)
    {
        _filePath = filePath;
    }

    public BrowserState Load()
    {
        try
        {
            if (!File.Exists(_filePath))
                return new BrowserState();

            return JsonSerializer.Deserialize<BrowserState>(File.ReadAllText(_filePath)) ?? new BrowserState();
        }
        catch
        {
            return new BrowserState();
        }
    }

    public void Save(BrowserState state)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var temporaryPath = _filePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(state, Options));
        File.Move(temporaryPath, _filePath, true);
    }
}
