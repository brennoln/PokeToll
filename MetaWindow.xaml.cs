using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BigoDAOIdleHub;

public partial class MetaWindow : Window
{
    private readonly string _dataRoot;
    private List<MetaPokemonEntry> _entries = new();
    private MetaPokemonEntry? _editing;
    private bool _initializing = true;

    private static readonly string[] Phases = { "Início / Kanto", "Liga / Johto", "Johto / Late-Game", "Farm / Economia" };
    private static readonly string[] Tiers = { "S", "A", "B" };

    public MetaWindow(string dataRoot)
    {
        InitializeComponent();
        _dataRoot = dataRoot;
        _entries = MetaRepository.LoadOrDefault(_dataRoot);

        PhaseFilter.Items.Add("Todas as fases");
        foreach (var p in Phases) PhaseFilter.Items.Add(p);
        PhaseFilter.SelectedIndex = 0;

        TierFilter.Items.Add("Todos");
        foreach (var t in Tiers) TierFilter.Items.Add("Tier " + t);
        TierFilter.SelectedIndex = 0;

        foreach (var t in Tiers) EditTier.Items.Add(t);
        EditTier.SelectedIndex = 0;

        foreach (var p in Phases) EditPhase.Items.Add(p);
        EditPhase.SelectedIndex = 0;

        foreach (var type in TypeChart.AllTypes) EnemyType1.Items.Add(type);
        EnemyType2.Items.Add("(Nenhum)");
        foreach (var type in TypeChart.AllTypes) EnemyType2.Items.Add(type);
        EnemyType1.SelectedItem = "Psíquico";
        EnemyType2.SelectedIndex = 0;

        foreach (var n in NatureChart.All) IvNatureCombo.Items.Add(n.Name);
        IvNatureCombo.SelectedItem = "Naughty";
        IvRoleCombo.Items.Add("Atacante Especial (Alakazam, Blastoise, Gengar)");
        IvRoleCombo.Items.Add("Atacante Físico (Graveler, Gyarados, Scizor)");
        IvRoleCombo.Items.Add("Tanque / Suporte (Snorlax, Blastoise)");
        IvRoleCombo.SelectedIndex = 0;

        _initializing = false;
        SelectTab(0);
        RenderMetaList();
        RenderTypeChart();
        UpdateIvCalculation();
        RenderNatureDictionary();
    }

    private void SelectTab(int tabIndex)
    {
        MetaView.Visibility = tabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        TypeView.Visibility = tabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        IvView.Visibility = tabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        MetaTabBtn.Background = new SolidColorBrush(tabIndex == 0 ? Color.FromRgb(24, 172, 99) : Color.FromRgb(32, 54, 43));
        TypeTabBtn.Background = new SolidColorBrush(tabIndex == 1 ? Color.FromRgb(24, 172, 99) : Color.FromRgb(32, 54, 43));
        IvTabBtn.Background = new SolidColorBrush(tabIndex == 2 ? Color.FromRgb(24, 172, 99) : Color.FromRgb(32, 54, 43));
    }

    private void MetaTab_Click(object sender, RoutedEventArgs e) => SelectTab(0);
    private void TypeTab_Click(object sender, RoutedEventArgs e) => SelectTab(1);
    private void IvTab_Click(object sender, RoutedEventArgs e) => SelectTab(2);

    private void FilterChanged(object sender, EventArgs e)
    {
        if (_initializing) return;
        RenderMetaList();
    }

    private void ClearFilter_Click(object sender, RoutedEventArgs e)
    {
        _initializing = true;
        SearchBox.Clear();
        PhaseFilter.SelectedIndex = 0;
        TierFilter.SelectedIndex = 0;
        _initializing = false;
        RenderMetaList();
    }

    private void RenderMetaList()
    {
        MetaList.Children.Clear();
        var query = SearchBox.Text.Trim();
        var phase = PhaseFilter.SelectedItem as string ?? "Todas as fases";
        var tierFilter = TierFilter.SelectedItem as string ?? "Todos";

        var filtered = _entries.Where(e =>
        {
            if (phase != "Todas as fases" && !string.Equals(e.Phase, phase, StringComparison.OrdinalIgnoreCase)) return false;
            if (tierFilter != "Todos" && !string.Equals("Tier " + e.Tier, tierFilter, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(query)) return true;
            return e.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || e.Types.Contains(query, StringComparison.OrdinalIgnoreCase)
                || e.Role.Contains(query, StringComparison.OrdinalIgnoreCase)
                || e.Notes.Contains(query, StringComparison.OrdinalIgnoreCase);
        }).OrderBy(e => e.Tier switch { "S" => 0, "A" => 1, _ => 2 }).ThenBy(e => e.Name).ToList();

        if (filtered.Count == 0)
        {
            MetaList.Children.Add(new TextBlock
            {
                Text = "Nenhum Pokémon encontrado para esse filtro. Você pode adicionar um novo no painel à direita.",
                Foreground = new SolidColorBrush(Color.FromRgb(155, 175, 163)),
                Margin = new Thickness(12),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        foreach (var entry in filtered)
        {
            MetaList.Children.Add(BuildMetaCard(entry));
        }
    }

    private Border BuildMetaCard(MetaPokemonEntry entry)
    {
        var tierColor = entry.Tier switch
        {
            "S" => Color.FromRgb(62, 226, 124),
            "A" => Color.FromRgb(107, 198, 231),
            _ => Color.FromRgb(245, 204, 128)
        };

        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(23, 39, 31)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(42, 74, 56)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var root = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };

        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var editBtn = new Button { Content = "Editar", Padding = new Thickness(8, 3, 8, 3), FontSize = 11, Margin = new Thickness(0, 0, 5, 0) };
        editBtn.Click += (_, _) => LoadForEdit(entry);
        var delBtn = new Button { Content = "Excluir", Padding = new Thickness(8, 3, 8, 3), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(255, 140, 140)) };
        delBtn.Click += (_, _) => DeleteEntry(entry);
        actions.Children.Add(editBtn);
        actions.Children.Add(delBtn);
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var badge = new Border
        {
            Background = new SolidColorBrush(tierColor),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(0, 0, 8, 0),
            Child = new TextBlock { Text = "Tier " + entry.Tier, Foreground = new SolidColorBrush(Color.FromRgb(12, 20, 17)), FontWeight = FontWeights.Bold, FontSize = 11 }
        };
        titleStack.Children.Add(badge);
        titleStack.Children.Add(new TextBlock { Text = entry.Name, FontWeight = FontWeights.Bold, FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(titleStack);
        root.Children.Add(header);

        root.Children.Add(new TextBlock
        {
            Text = $"Tipos: {entry.Types}   •   Fase: {entry.Phase}   •   Função: {entry.Role}",
            Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4)
        });

        root.Children.Add(new TextBlock
        {
            Text = $"Natureza: {entry.Nature}   •   Foco IVs: {entry.PriorityStats}",
            Foreground = new SolidColorBrush(Color.FromRgb(107, 231, 156)),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6)
        });

        if (!string.IsNullOrWhiteSpace(entry.Notes))
        {
            root.Children.Add(new TextBlock
            {
                Text = entry.Notes,
                Foreground = new SolidColorBrush(Color.FromRgb(230, 244, 234)),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
        }

        card.Child = root;
        return card;
    }

    private void LoadForEdit(MetaPokemonEntry entry)
    {
        _editing = entry;
        FormTitle.Text = "EDITANDO: " + entry.Name;
        SaveEntryBtn.Content = "Salvar alterações";
        EditName.Text = entry.Name;
        EditTier.SelectedItem = entry.Tier;
        EditPhase.SelectedItem = Phases.Contains(entry.Phase) ? entry.Phase : Phases[0];
        EditTypes.Text = entry.Types;
        EditRole.Text = entry.Role;
        EditNature.Text = entry.Nature;
        EditStats.Text = entry.PriorityStats;
        EditNotes.Text = entry.Notes;
    }

    private void NewEntry_Click(object sender, RoutedEventArgs e)
    {
        _editing = null;
        FormTitle.Text = "ADICIONAR AO META";
        SaveEntryBtn.Content = "+ Salvar no Meta";
        EditName.Clear();
        EditTypes.Clear();
        EditRole.Clear();
        EditNature.Clear();
        EditStats.Clear();
        EditNotes.Clear();
        EditTier.SelectedIndex = 0;
        EditPhase.SelectedIndex = 0;
    }

    private void SaveEntry_Click(object sender, RoutedEventArgs e)
    {
        var name = EditName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("Informe o nome do Pokémon.");
            return;
        }

        var target = _editing ?? new MetaPokemonEntry();
        target.Name = name;
        target.Tier = EditTier.SelectedItem as string ?? "A";
        target.Phase = EditPhase.SelectedItem as string ?? Phases[0];
        target.Types = EditTypes.Text.Trim();
        target.Role = EditRole.Text.Trim();
        target.Nature = EditNature.Text.Trim();
        target.PriorityStats = EditStats.Text.Trim();
        target.Notes = EditNotes.Text.Trim();

        if (_editing == null) _entries.Add(target);
        MetaRepository.Save(_dataRoot, _entries);
        NewEntry_Click(sender, e);
        RenderMetaList();
    }

    private void DeleteEntry(MetaPokemonEntry entry)
    {
        if (MessageBox.Show($"Remover {entry.Name} da sua lista de meta?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _entries.Remove(entry);
        MetaRepository.Save(_dataRoot, _entries);
        if (_editing == entry) NewEntry_Click(this, new RoutedEventArgs());
        RenderMetaList();
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Restaurar a lista padrão do Meta PokéAFK? Suas edições personalizadas serão substituídas.", "Restaurar padrão", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _entries = MetaRepository.CreateDefaultMeta();
        MetaRepository.Save(_dataRoot, _entries);
        NewEntry_Click(sender, e);
        RenderMetaList();
    }

    private void TypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        RenderTypeChart();
    }

    private void GymPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        var parts = tag.Split('|');
        _initializing = true;
        EnemyType1.SelectedItem = parts[0];
        EnemyType2.SelectedItem = parts.Length > 1 && !string.IsNullOrEmpty(parts[1]) ? parts[1] : "(Nenhum)";
        _initializing = false;
        RenderTypeChart();
    }

    private void RenderTypeChart()
    {
        SuperEffectivePanel.Children.Clear();
        NotEffectivePanel.Children.Clear();
        ImmunePanel.Children.Clear();

        var t1 = EnemyType1.SelectedItem as string ?? "Psíquico";
        var t2 = EnemyType2.SelectedItem as string;

        var results = TypeChart.AllTypes
            .Select(atk => (Type: atk, Mult: TypeChart.Multiplier(atk, t1, t2)))
            .ToList();

        foreach (var item in results.Where(r => r.Mult > 1.0).OrderByDescending(r => r.Mult))
            SuperEffectivePanel.Children.Add(MakeMultiplierRow(item.Type, $"{item.Mult:0.##}x", Color.FromRgb(62, 226, 124)));

        foreach (var item in results.Where(r => r.Mult > 0 && r.Mult < 1.0).OrderBy(r => r.Mult))
            NotEffectivePanel.Children.Add(MakeMultiplierRow(item.Type, $"{item.Mult:0.##}x", Color.FromRgb(245, 204, 128)));

        foreach (var item in results.Where(r => r.Mult == 0))
            ImmunePanel.Children.Add(MakeMultiplierRow(item.Type, "0x", Color.FromRgb(255, 123, 123)));

        if (SuperEffectivePanel.Children.Count == 0)
            SuperEffectivePanel.Children.Add(new TextBlock { Text = "Nenhuma fraqueza.", Foreground = Brushes.Gray });
        if (NotEffectivePanel.Children.Count == 0)
            NotEffectivePanel.Children.Add(new TextBlock { Text = "Nenhuma resistência.", Foreground = Brushes.Gray });
        if (ImmunePanel.Children.Count == 0)
            ImmunePanel.Children.Add(new TextBlock { Text = "Nenhuma imunidade.", Foreground = Brushes.Gray });
    }

    private static Border MakeMultiplierRow(string typeName, string label, Color color) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(18, 30, 24)),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(10, 6, 10, 6),
        Margin = new Thickness(0, 0, 0, 5),
        Child = new DockPanel
        {
            Children =
            {
                new TextBlock { Text = label, Foreground = new SolidColorBrush(color), FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right },
                new TextBlock { Text = typeName, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold }
            }
        }
    };

    private void IvInputChanged(object sender, EventArgs e)
    {
        if (_initializing) return;
        UpdateIvCalculation();
    }

    private void NatureSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (_initializing) return;
        RenderNatureDictionary();
    }

    private static int ParseIv(TextBox box) =>
        int.TryParse(box.Text.Trim(), out int val) ? Math.Clamp(val, 0, 31) : 0;

    private void UpdateIvCalculation()
    {
        int hp = ParseIv(IvHp), atk = ParseIv(IvAtk), def = ParseIv(IvDef);
        int spa = ParseIv(IvSpa), spd = ParseIv(IvSpd), spe = ParseIv(IvSpe);
        int sum = hp + atk + def + spa + spd + spe;
        double pct = sum / 186.0 * 100.0;
        string tier = NatureChart.EstimateTier(pct);

        IvSummaryTitle.Text = $"{tier} — {pct:F0}% ({sum}/186 IVs)";
        IvSummaryTitle.Foreground = new SolidColorBrush(pct >= 80 ? Color.FromRgb(62, 226, 124) : pct >= 70 ? Color.FromRgb(107, 198, 231) : Color.FromRgb(245, 204, 128));

        var natureName = IvNatureCombo.SelectedItem as string ?? "Bashful";
        var info = NatureChart.All.FirstOrDefault(n => n.Name == natureName) ?? NatureChart.All[0];
        IvNatureEffect.Text = info.UpStat == "Neutra"
            ? $"Natureza {info.Name}: Neutra (sem bônus nem penalidade)."
            : $"Natureza {info.Name}: sobe {info.UpStat} | cai {info.DownStat}.";

        int roleIdx = IvRoleCombo.SelectedIndex;
        int mainIv = roleIdx == 0 ? spa : roleIdx == 1 ? atk : hp;
        bool badNature = (roleIdx == 0 && info.DownStat.StartsWith("AT.E")) || (roleIdx == 1 && info.DownStat.StartsWith("ATQ"));
        bool goodNature = (roleIdx == 0 && (info.UpStat.StartsWith("AT.E") || info.UpStat.StartsWith("VEL")))
                       || (roleIdx == 1 && (info.UpStat.StartsWith("ATQ") || info.UpStat.StartsWith("VEL")))
                       || (roleIdx == 2 && (info.UpStat.StartsWith("DEF") || info.UpStat.StartsWith("DF.E")));

        string verdict;
        if (pct >= 80 && !badNature && mainIv >= 20)
            verdict = "Veredito: EXCELENTE! Vale muito a pena upar e evoluir.";
        else if (pct >= 70 && !badNature && mainIv >= 18)
            verdict = goodNature ? "Veredito: MUITO BOM! Ótimo para progressão e Liga." : "Veredito: BOM! IVs fortes, vale usar até achar natureza perfeita.";
        else if (badNature)
            verdict = "Veredito: CUIDADO — a Natureza reduz o atributo principal desse Pokémon. Só use provisoriamente.";
        else
            verdict = "Veredito: FRACO/MEDIANO — evite gastar recursos pesados; substitua quando achar Tier 1 ou 2 melhor.";

        IvVerdict.Text = verdict;
    }

    private void RenderNatureDictionary()
    {
        NatureListPanel.Children.Clear();
        var q = NatureSearchBox.Text.Trim();
        var items = NatureChart.All.Where(n =>
            string.IsNullOrEmpty(q)
            || n.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || n.UpStat.Contains(q, StringComparison.OrdinalIgnoreCase)
            || n.DownStat.Contains(q, StringComparison.OrdinalIgnoreCase)
            || n.BestFor.Contains(q, StringComparison.OrdinalIgnoreCase));

        foreach (var n in items)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(16, 28, 22)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(42, 74, 56)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Text = n.UpStat == "Neutra" ? $"{n.Name}  —  Neutra" : $"{n.Name}  |  +{n.UpStat}   /   {n.DownStat}",
                            Foreground = new SolidColorBrush(n.UpStat == "Neutra" ? Color.FromRgb(180, 200, 188) : Color.FromRgb(62, 226, 124)),
                            FontWeight = FontWeights.Bold,
                            FontSize = 13
                        },
                        new TextBlock
                        {
                            Text = "Ideal para: " + n.BestFor,
                            Foreground = new SolidColorBrush(Color.FromRgb(220, 236, 225)),
                            FontSize = 12,
                            TextWrapping = TextWrapping.Wrap
                        }
                    }
                }
            };
            NatureListPanel.Children.Add(card);
        }
    }
}
