namespace GameTimeGuard.Services.Discovery;

/// <summary>
/// Small curated fallback for common games whose process name is not helpful.
/// Steam/Epic/Battle.net/Xbox/Game Bar manifests remain the primary sources;
/// there is no official universal public executable catalog.
/// </summary>
public static class GameExeCatalog
{
    private static readonly Dictionary<string, string> Names =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["eldenring.exe"] = "Elden Ring",
            ["sekiro.exe"] = "Sekiro: Shadows Die Twice",
            ["cs2.exe"] = "Counter-Strike 2",
            ["csgo.exe"] = "Counter-Strike: Global Offensive",
            ["dota2.exe"] = "Dota 2",
            ["gta5.exe"] = "Grand Theft Auto V",
            ["gtav.exe"] = "Grand Theft Auto V",
            ["rdr2.exe"] = "Red Dead Redemption 2",
            ["witcher3.exe"] = "The Witcher 3: Wild Hunt",
            ["cyberpunk2077.exe"] = "Cyberpunk 2077",
            ["fallout4.exe"] = "Fallout 4",
            ["skyrimse.exe"] = "The Elder Scrolls V: Skyrim Special Edition",
            ["minecraft.windows.exe"] = "Minecraft",
            ["minecraft.exe"] = "Minecraft",
            ["modern warships.exe"] = "Modern Warships",
            ["aces.exe"] = "War Thunder",
            ["dcs.exe"] = "DCS World",
            ["uagame.exe"] = "暗区突围：无限",
            ["pes2017.exe"] = "Pro Evolution Soccer 2017",
            ["fifa23.exe"] = "FIFA 23",
            ["fc24.exe"] = "EA SPORTS FC 24",
            ["drl simulator.exe"] = "The Drone Racing League Simulator",
            ["uncrashed.exe"] = "Uncrashed : FPV Drone Simulator",
            ["plantsvszombies.exe"] = "Plants vs. Zombies",
            ["hl2.exe"] = "Half-Life 2",
            ["portal2.exe"] = "Portal 2",
            ["l4d2.exe"] = "Left 4 Dead 2",
            ["terraria.exe"] = "Terraria",
            ["stardew valley.exe"] = "Stardew Valley",
            ["among us.exe"] = "Among Us",
            ["valheim.exe"] = "Valheim",
            ["rustclient.exe"] = "Rust",
            ["arkascended.exe"] = "ARK: Survival Ascended",
            ["shootergame.exe"] = "ARK: Survival Evolved",
            ["beamng.drive.exe"] = "BeamNG.drive",
            ["eurotrucks2.exe"] = "Euro Truck Simulator 2",
            ["americantrucks.exe"] = "American Truck Simulator",
            ["msfs.exe"] = "Microsoft Flight Simulator",
            ["flight simulator.exe"] = "Microsoft Flight Simulator",
            ["forza horizon 5.exe"] = "Forza Horizon 5",
            ["fh5.exe"] = "Forza Horizon 5",
            ["destiny2.exe"] = "Destiny 2",
            ["r5apex.exe"] = "Apex Legends",
            ["valorant.exe"] = "VALORANT",
            ["league of legends.exe"] = "League of Legends",
            ["genshinimpact.exe"] = "Genshin Impact",
            ["starrail.exe"] = "Honkai: Star Rail",
            ["wutheringwaves.exe"] = "Wuthering Waves"
        };

    public static string? Resolve(string processOrExecutable)
    {
        var name = Path.GetFileName((processOrExecutable ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name += ".exe";
        }

        return Names.TryGetValue(name, out var mapped) ? mapped : null;
    }
}
