using System.Collections.Generic;
using DataEditor.Core.Data;

namespace DataEditor.App.ViewModels
{
    public sealed class TableItemViewModel : ObservableObject
    {
        public TableItemViewModel(TableData table)
        {
            Table = table;
        }

        public TableData Table { get; }
        public string Key => Table.Schema.Key;
        public string DisplayName => Table.Schema.DisplayName;
        public string Kind => Table.Schema.Kind.ToString();
        public bool LoadedBySim => Table.Schema.LoadedBySim;
        public int RowCount => Table.Rows.Count;
        public string CountText => RowCount.ToString();

        public string Display => LoadedBySim ? DisplayName : DisplayName + "（未接线）";

        public void Refresh()
        {
            OnPropertyChanged(nameof(RowCount));
            OnPropertyChanged(nameof(CountText));
        }
    }
}
