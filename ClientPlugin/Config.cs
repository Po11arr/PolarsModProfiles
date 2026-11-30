using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using PolarsModProfiles.Settings;
using PolarsModProfiles.Settings.Elements;

namespace PolarsModProfiles;

// Settings, shown in a dialog from Pulsar's config button. Stored by ConfigStorage in the
// game's Storage folder; every option has a default, so the file is never required.
public class Config : INotifyPropertyChanged
{
    #region Options

    private bool hideCategoryButtons;

    #endregion

    #region User interface

    public readonly string Title = "Polar's Mod Profiles";

    [Separator("Workshop mod screen")]
    [Checkbox(label: "Hide category buttons", description: "Hide the row of category icons above Available mods. Takes effect the next time the mod screen opens")]
    public bool HideCategoryButtons
    {
        get => hideCategoryButtons;
        set => SetField(ref hideCategoryButtons, value);
    }

    #endregion

    #region Property change notification boilerplate

    public static readonly Config Default = new Config();
    public static readonly Config Current = ConfigStorage.Load();

    public event PropertyChangedEventHandler PropertyChanged;

    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    #endregion
}
