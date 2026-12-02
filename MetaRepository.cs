using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BigoDAOIdleHub;

public sealed class MetaPokemonEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Tier { get; set; } = "A";
    public string Types { get; set; } = "";
    public string Phase { get; set; } = "Kanto";
    public string Role { get; set; } = "";
    public string Nature { get; set; } = "";
    public string PriorityStats { get; set; } = "";
    public string Notes { get; set; } = "";
}

public static class MetaRepository
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string GetMetaPath(string dataRoot) => Path.Combine(dataRoot, "pokeafk-meta.json");

    public static List<MetaPokemonEntry> LoadOrDefault(string dataRoot)
    {
        var path = GetMetaPath(dataRoot);
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<List<MetaPokemonEntry>>(File.ReadAllText(path));
                if (loaded is { Count: > 0 }) return loaded;
            }
        }
        catch { /* Fallback to defaults */ }

        var defaults = CreateDefaultMeta();
        Save(dataRoot, defaults);
        return defaults;
    }

    public static void Save(string dataRoot, IEnumerable<MetaPokemonEntry> entries)
    {
        Directory.CreateDirectory(dataRoot);
        var path = GetMetaPath(dataRoot);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries.ToList(), JsonOpts));
        File.Move(temp, path, true);
    }

    public static List<MetaPokemonEntry> CreateDefaultMeta() => new()
    {
        new()
        {
            Name = "Alakazam (Abra)",
            Tier = "S",
            Types = "Psíquico",
            Phase = "Liga / Johto",
            Role = "Sweeper Especial",
            Nature = "Timid / Modest",
            PriorityStats = "Sp.Atk, Speed",
            Notes = "Um dos maiores custo-benefício para carregar Kanto, Elite 4 e transição para Johto. Evoluir rápido e focar golpes Psíquicos."
        },
        new()
        {
            Name = "Squirtle / Blastoise",
            Tier = "S",
            Types = "Água",
            Phase = "Início / Kanto",
            Role = "Inicial / Tanque & Dano",
            Nature = "Modest / Bold",
            PriorityStats = "Sp.Atk, HP, Def",
            Notes = "Inicial mais recomendado pela comunidade para progressão suave nos primeiros ginásios (Brock, Giovanni, Blaine) e boa sustentação AFK."
        },
        new()
        {
            Name = "Gyarados (Magikarp)",
            Tier = "S",
            Types = "Água / Voador",
            Phase = "Liga / Johto",
            Role = "Bruiser Físico",
            Nature = "Adamant / Jolly",
            PriorityStats = "Atk, Speed, HP",
            Notes = "Muito acessível via pesca/farm inicial e escala extremamente bem até a Liga Pokémon e chefes."
        },
        new()
        {
            Name = "Scizor (Scyther)",
            Tier = "S",
            Types = "Inseto / Aço",
            Phase = "Liga / Johto",
            Role = "DPS Físico / Tanque",
            Nature = "Adamant",
            PriorityStats = "Atk, HP, Def",
            Notes = "Excelente tipagem defensiva (só fraqueza 4x a Fogo) e ótimo desempenho em lutas longas e contra Psíquicos como Sabrina."
        },
        new()
        {
            Name = "Charizard",
            Tier = "A",
            Types = "Fogo / Voador",
            Phase = "Início / Kanto",
            Role = "Atacante Especial",
            Nature = "Timid / Modest",
            PriorityStats = "Sp.Atk, Speed",
            Notes = "Ótimo dano em área/rápido contra Erika e Koga; cuidado com fraqueza 4x a Pedra."
        },
        new()
        {
            Name = "Gengar (Gastly)",
            Tier = "S",
            Types = "Fantasma / Veneno",
            Phase = "Liga / Johto",
            Role = "Glass Cannon Especial",
            Nature = "Timid / Modest",
            PriorityStats = "Sp.Atk, Speed",
            Notes = "Velocidade e Sp.Atk altíssimos para farm rápido e cobertura contra Psíquicos e Fantasmas."
        },
        new()
        {
            Name = "Graveler / Golem",
            Tier = "A",
            Types = "Pedra / Terrestre",
            Phase = "Início / Kanto",
            Role = "Tanque Físico / Farm",
            Nature = "Adamant / Impish",
            PriorityStats = "Atk, Def, HP",
            Notes = "Excelente contra Lt. Surge (Elétrico) e Pokémon normais/voadores no farm AFK de rotas intermediárias."
        },
        new()
        {
            Name = "Snorlax",
            Tier = "A",
            Types = "Normal",
            Phase = "Liga / Johto",
            Role = "Tanque / Sustentação",
            Nature = "Adamant / Careful",
            PriorityStats = "HP, Atk, Sp.Def",
            Notes = "Aguenta muito dano em caçadas AFK prolongadas, reduzindo idas ao Poke Center."
        },
        new()
        {
            Name = "Dragonite",
            Tier = "S",
            Types = "Dragão / Voador",
            Phase = "Johto / Late-Game",
            Role = "Pseudo-Lendário All-Rounder",
            Nature = "Adamant / Jolly",
            PriorityStats = "Atk, Speed, HP",
            Notes = "Stats base muito altos para conteúdo avançado, eventos, Raids e Liga."
        },
        new()
        {
            Name = "Tyranitar",
            Tier = "S",
            Types = "Pedra / Sombrio",
            Phase = "Johto / Late-Game",
            Role = "Pseudo-Lendário DPS/Tanque",
            Nature = "Adamant",
            PriorityStats = "Atk, HP, Def",
            Notes = "Forte no late-game e contra equipes Psíquicas/Fantasmas em Johto."
        },
        new()
        {
            Name = "Machamp",
            Tier = "A",
            Types = "Lutador",
            Phase = "Liga / Johto",
            Role = "Atacante Físico",
            Nature = "Adamant",
            PriorityStats = "Atk, HP",
            Notes = "Muito útil contra times Normal, Pedra, Gelo e Sombrio na Elite 4."
        },
        new()
        {
            Name = "Shiny / Bons IVs (Filtro)",
            Tier = "S",
            Types = "Qualquer",
            Phase = "Farm / Economia",
            Role = "RMT / Mercado",
            Nature = "Favorável ao dano/speed",
            PriorityStats = "IVs altos no atributo principal",
            Notes = "Para economia e Poke Market, priorize capturar Shinys e Pokémon meta (Abra, Magikarp, Scyther, Gastly) com IVs altos e Natureza certa."
        }
    };
}

public static class TypeChart
{
    public static readonly string[] AllTypes =
    {
        "Normal", "Fogo", "Água", "Planta", "Elétrico", "Gelo",
        "Lutador", "Venenoso", "Terrestre", "Voador", "Psíquico", "Inseto",
        "Pedra", "Fantasma", "Dragão", "Sombrio", "Aço", "Fada"
    };

    // Attacking type -> Defending type -> multiplier
    private static readonly Dictionary<string, Dictionary<string, double>> Chart = new()
    {
        ["Normal"] = new() { ["Pedra"] = 0.5, ["Fantasma"] = 0, ["Aço"] = 0.5 },
        ["Fogo"] = new() { ["Fogo"] = 0.5, ["Água"] = 0.5, ["Planta"] = 2, ["Gelo"] = 2, ["Inseto"] = 2, ["Pedra"] = 0.5, ["Dragão"] = 0.5, ["Aço"] = 2 },
        ["Água"] = new() { ["Fogo"] = 2, ["Água"] = 0.5, ["Planta"] = 0.5, ["Terrestre"] = 2, ["Pedra"] = 2, ["Dragão"] = 0.5 },
        ["Planta"] = new() { ["Fogo"] = 0.5, ["Água"] = 2, ["Planta"] = 0.5, ["Venenoso"] = 0.5, ["Terrestre"] = 2, ["Voador"] = 0.5, ["Inseto"] = 0.5, ["Pedra"] = 2, ["Dragão"] = 0.5, ["Aço"] = 0.5 },
        ["Elétrico"] = new() { ["Água"] = 2, ["Planta"] = 0.5, ["Elétrico"] = 0.5, ["Terrestre"] = 0, ["Voador"] = 2, ["Dragão"] = 0.5 },
        ["Gelo"] = new() { ["Fogo"] = 0.5, ["Água"] = 0.5, ["Planta"] = 2, ["Gelo"] = 0.5, ["Terrestre"] = 2, ["Voador"] = 2, ["Dragão"] = 2, ["Aço"] = 0.5 },
        ["Lutador"] = new() { ["Normal"] = 2, ["Gelo"] = 2, ["Venenoso"] = 0.5, ["Voador"] = 0.5, ["Psíquico"] = 0.5, ["Inseto"] = 0.5, ["Pedra"] = 2, ["Fantasma"] = 0, ["Sombrio"] = 2, ["Aço"] = 2, ["Fada"] = 0.5 },
        ["Venenoso"] = new() { ["Planta"] = 2, ["Venenoso"] = 0.5, ["Terrestre"] = 0.5, ["Pedra"] = 0.5, ["Fantasma"] = 0.5, ["Aço"] = 0, ["Fada"] = 2 },
        ["Terrestre"] = new() { ["Fogo"] = 2, ["Planta"] = 0.5, ["Elétrico"] = 2, ["Venenoso"] = 2, ["Voador"] = 0, ["Inseto"] = 0.5, ["Pedra"] = 2, ["Aço"] = 2 },
        ["Voador"] = new() { ["Planta"] = 2, ["Elétrico"] = 0.5, ["Lutador"] = 2, ["Inseto"] = 2, ["Pedra"] = 0.5, ["Aço"] = 0.5 },
        ["Psíquico"] = new() { ["Lutador"] = 2, ["Venenoso"] = 2, ["Psíquico"] = 0.5, ["Sombrio"] = 0, ["Aço"] = 0.5 },
        ["Inseto"] = new() { ["Fogo"] = 0.5, ["Planta"] = 2, ["Lutador"] = 0.5, ["Venenoso"] = 0.5, ["Voador"] = 0.5, ["Psíquico"] = 2, ["Fantasma"] = 0.5, ["Sombrio"] = 2, ["Aço"] = 0.5, ["Fada"] = 0.5 },
        ["Pedra"] = new() { ["Fogo"] = 2, ["Gelo"] = 2, ["Lutador"] = 0.5, ["Terrestre"] = 0.5, ["Voador"] = 2, ["Inseto"] = 2, ["Aço"] = 0.5 },
        ["Fantasma"] = new() { ["Normal"] = 0, ["Psíquico"] = 2, ["Fantasma"] = 2, ["Sombrio"] = 0.5 },
        ["Dragão"] = new() { ["Dragão"] = 2, ["Aço"] = 0.5, ["Fada"] = 0 },
        ["Sombrio"] = new() { ["Lutador"] = 0.5, ["Psíquico"] = 2, ["Fantasma"] = 2, ["Sombrio"] = 0.5, ["Fada"] = 0.5 },
        ["Aço"] = new() { ["Fogo"] = 0.5, ["Água"] = 0.5, ["Elétrico"] = 0.5, ["Gelo"] = 2, ["Pedra"] = 2, ["Aço"] = 0.5, ["Fada"] = 2 },
        ["Fada"] = new() { ["Fogo"] = 0.5, ["Lutador"] = 2, ["Venenoso"] = 0.5, ["Dragão"] = 2, ["Sombrio"] = 2, ["Aço"] = 0.5 }
    };

    public static double Multiplier(string attackingType, string defendingType1, string? defendingType2 = null)
    {
        double mult = 1.0;
        if (Chart.TryGetValue(attackingType, out var map1) && map1.TryGetValue(defendingType1, out var m1)) mult *= m1;
        if (!string.IsNullOrEmpty(defendingType2) && defendingType2 != "(Nenhum)" && defendingType2 != defendingType1 &&
            Chart.TryGetValue(attackingType, out var map2) && map2.TryGetValue(defendingType2, out var m2)) mult *= m2;
        return mult;
    }
}

public sealed record NatureInfo(string Name, string UpStat, string DownStat, string BestFor);

public static class NatureChart
{
    public static readonly NatureInfo[] All =
    {
        new("Adamant", "ATQ (+10%)", "AT.E (-10%)", "Atacante Físico (Gyarados, Scizor, Golem)"),
        new("Jolly", "VEL (+10%)", "AT.E (-10%)", "Atacante Físico Rápido (Gyarados, Scyther)"),
        new("Modest", "AT.E (+10%)", "ATQ (-10%)", "Atacante Especial (Alakazam, Blastoise, Gengar)"),
        new("Timid", "VEL (+10%)", "ATQ (-10%)", "Atacante Especial Rápido (Alakazam, Gengar)"),
        new("Brave", "ATQ (+10%)", "VEL (-10%)", "Tanque Físico Lento (Golem, Snorlax)"),
        new("Quiet", "AT.E (+10%)", "VEL (-10%)", "Atacante Especial Lento"),
        new("Impish", "DEF (+10%)", "AT.E (-10%)", "Tanque Físico (Golem, Steelix)"),
        new("Careful", "DF.E (+10%)", "AT.E (-10%)", "Tanque Especial Físico (Snorlax)"),
        new("Bold", "DEF (+10%)", "ATQ (-10%)", "Tanque Especial (Blastoise)"),
        new("Calm", "DF.E (+10%)", "ATQ (-10%)", "Suporte / Tanque Especial"),
        new("Naughty", "ATQ (+10%)", "DF.E (-10%)", "Atacante Físico (menos defesa esp.)"),
        new("Lonely", "ATQ (+10%)", "DEF (-10%)", "Atacante Físico"),
        new("Mild", "AT.E (+10%)", "DEF (-10%)", "Atacante Especial"),
        new("Rash", "AT.E (+10%)", "DF.E (-10%)", "Atacante Especial"),
        new("Naive", "VEL (+10%)", "DF.E (-10%)", "Atacante Misto / Rápido"),
        new("Hasty", "VEL (+10%)", "DEF (-10%)", "Atacante Misto / Rápido"),
        new("Relaxed", "DEF (+10%)", "VEL (-10%)", "Tanque Lento"),
        new("Sassy", "DF.E (+10%)", "VEL (-10%)", "Tanque Especial Lento"),
        new("Lax", "DEF (+10%)", "DF.E (-10%)", "Defensivo Físico"),
        new("Gentle", "DF.E (+10%)", "DEF (-10%)", "Defensivo Especial"),
        new("Bashful", "Neutra", "Neutra", "Equilibrada (sem bônus nem perda)"),
        new("Docile", "Neutra", "Neutra", "Equilibrada (sem bônus nem perda)"),
        new("Hardy", "Neutra", "Neutra", "Equilibrada (sem bônus nem perda)"),
        new("Quirky", "Neutra", "Neutra", "Equilibrada (sem bônus nem perda)"),
        new("Serious", "Neutra", "Neutra", "Equilibrada (sem bônus nem perda)")
    };

    public static string EstimateTier(double percent) => percent switch
    {
        >= 80 => "Tier 1",
        >= 72 => "Tier 2",
        >= 60 => "Tier 3",
        >= 45 => "Tier 4",
        _ => "Tier 5"
    };
}
