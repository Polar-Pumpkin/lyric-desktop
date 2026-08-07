using System.Windows;
using System.Windows.Controls;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Lyrics;

namespace LyricOverlay.App;

/// <summary>
/// Shared base for the lyrics elements (vertical multi-line and karaoke single-line):
/// holds the loaded document, the content-availability rule, and the global translation
/// setting that gates translations across all lyrics elements.
/// </summary>
public abstract class LyricsVisualBase<TConfig> : OverlayVisual<TConfig>
    where TConfig : LyricsElementConfig
{
    protected const double TranslationFontScale = 0.55;

    private LyricsDocument? _document;
    private bool _globalShowTranslation = true;

    protected LyricsVisualBase(TConfig config, Canvas canvas, Action onLayoutChanged)
        : base(config, canvas, onLayoutChanged)
    {
    }

    public override bool HasContent => _document is not null;

    /// <summary>Current lyrics document, or null when none is loaded.</summary>
    protected LyricsDocument? Document => _document;

    /// <summary>Global translation setting from the settings page; applies to all lyrics elements.</summary>
    public bool GlobalShowTranslation
    {
        get => _globalShowTranslation;
        set
        {
            if (_globalShowTranslation == value)
            {
                return;
            }

            _globalShowTranslation = value;
            RefreshTranslations();
        }
    }

    /// <summary>Sets the lyrics to display; null hides the element.</summary>
    public void SetDocument(LyricsDocument? document)
    {
        _document = document;
        OnDocumentChanged();
    }

    /// <summary>Hook for subclasses to react to a new (possibly null) document.</summary>
    protected virtual void OnDocumentChanged()
    {
    }

    /// <summary>Hook for subclasses to re-render translation state after the global setting changes.</summary>
    protected virtual void RefreshTranslations()
    {
    }
}
