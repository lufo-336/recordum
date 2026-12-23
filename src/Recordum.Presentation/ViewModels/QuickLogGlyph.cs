namespace Recordum.Presentation.ViewModels;

/// <summary>L'icona del log rapido sulla riga, come intenzione (la vista sceglie la geometria Lucide).</summary>
public enum QuickLogGlyph
{
    None,
    Check,
    Plus,
    Sliders,
    Pen,
    RotateCcw,
    /// <summary>Sessione ferma: il tocco avvia il timer (solo dove la testa lo chiede, onda 5).</summary>
    Play,
    /// <summary>Sessione che corre: il tocco la ferma e la registra.</summary>
    Stop,
}
