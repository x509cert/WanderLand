using System.Text.Json;

namespace Wanderland;

internal sealed class FieldBook
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wanderland");
    private static readonly string FileName = Path.Combine(Folder, "fieldbook.json");

    public int Build { get; set; }
    public int Hat { get; set; }
    public int Coat { get; set; }
    public int Pet { get; set; }
    public bool Glasses { get; set; }
    public bool DarkSkin { get; set; }
    public bool Feet { get; set; }
    public int Volume { get; set; } = 7;
    public HashSet<string> Discoveries { get; set; } = [];

    public static FieldBook Load()
    {
        if (!File.Exists(FileName)) return new();
        try
        {
            var book = JsonSerializer.Deserialize<FieldBook>(File.ReadAllText(FileName));
            if (book?.Discoveries == null || book.Volume is < 0 or > 10 || book.Build is < 0 or > 1 || book.Coat is < 0 or > 3 ||
                (uint)book.Hat >= Game.Hats.Length || (uint)book.Pet >= Game.Pets.Length)
                throw new JsonException("Invalid hiker preferences.");
            return book;
        }
        catch (JsonException ex)
        {
            string backup = FileName + $".{DateTime.UtcNow.Ticks}.bak";
            File.Move(FileName, backup);
            Console.Error.WriteLine($"Unreadable field book moved to {backup}: {ex.Message}");
            return new();
        }
    }

    public Game Begin(int seed)
    {
        Game game = new(seed) { Build = Build, Hat = Hat, Coat = Coat, Glasses = Glasses, DarkSkin = DarkSkin, Feet = Feet };
        game.SelectPet(Pet);
        game.Journal.UnionWith(Discoveries);
        return game;
    }

    public void Remember(Game game)
    {
        Build = game.Build;
        Hat = game.Hat;
        Coat = game.Coat;
        Glasses = game.Glasses;
        DarkSkin = game.DarkSkin;
        Pet = game.PetIndex;
        Feet = game.Feet;
        Discoveries.UnionWith(game.Journal);
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        string temp = Path.Combine(Folder, Path.GetRandomFileName());
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, FileName, true);
    }
}
