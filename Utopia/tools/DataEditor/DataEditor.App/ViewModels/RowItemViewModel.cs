using System;
using Avalonia.Media.Imaging;
using DataEditor.Core.Data;

namespace DataEditor.App.ViewModels
{
    public sealed class RowItemViewModel : ObservableObject, IDisposable
    {
        private Bitmap? _icon;
        private bool _iconLoaded;

        public RowItemViewModel(ContentStore store, RowDocument row)
        {
            Store = store;
            Row = row;
        }

        public ContentStore Store { get; }
        public RowDocument Row { get; }
        public string Id => Row.StringId ?? Row.RowKey;
        public string DisplayName => Row.DisplayName;
        public string Handle => Row.HandleText ?? "";
        public string File => Row.FileDisplay;

        public string LocalizedName
        {
            get
            {
                string? name = Store.LocalizedName(Row);
                return string.IsNullOrEmpty(name) ? "" : name!;
            }
        }

        public string Header => $"{Id}  {LocalizedName}".Trim();

        public Bitmap? Icon
        {
            get
            {
                if (!_iconLoaded)
                {
                    _iconLoaded = true;
                    string? path = Store.IconPath(Row);
                    if (path != null)
                    {
                        _icon?.Dispose();
                        try { _icon = new Bitmap(path); }
                        catch (System.Exception) { _icon = null; }
                    }
                }
                return _icon;
            }
        }

        public void Refresh()
        {
            OnPropertyChanged(nameof(Id));
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Handle));
            OnPropertyChanged(nameof(File));
            OnPropertyChanged(nameof(LocalizedName));
            OnPropertyChanged(nameof(Header));
        }

        public void Dispose()
        {
            _icon?.Dispose();
            _icon = null;
            _iconLoaded = false;
        }
    }
}
