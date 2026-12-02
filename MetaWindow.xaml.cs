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

        _initializing = false;
        SelectTab(meta: true);
        RenderMetaList();
        RenderTypeChart();
    }

    private void SelectTab(bool meta)
    {
        MetaView.Visibility = meta ? Visibility.Visible : Visibility.Collapsed;
        TypeView.Visibility = meta ? Visibility.Collapsed : Visibility.Visible;
        MetaTabBtn.Background = new SolidColorBrush(meta ? Color.FromRgb(24, 172, 99) : Color.FromRgb(32, 54, 43));
        TypeTabBtn.Background = new SolidColorBrush(!meta ? Color.FromRgb(24, 172, 99) : Color.FromRgb(32, 54, 43));
    }

    private void MetaTab_Click(object sender, RoutedEventArgs e) => SelectTab(true);
    private void TypeTab_Click(object sender, RoutedEventArgs e) => SelectTab(false);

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
}
