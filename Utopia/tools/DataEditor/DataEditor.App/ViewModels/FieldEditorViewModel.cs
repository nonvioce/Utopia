using System;
using System.Collections.Generic;
using DataEditor.App.Services;
using DataEditor.Core.Data;
using DataEditor.Core.Schema;

namespace DataEditor.App.ViewModels
{
    public sealed class FieldEditorViewModel : ObservableObject
    {
        private readonly Action<RowDocument> _beforeChange;
        private readonly Action _afterChange;
        private string _valueText = string.Empty;
        private string? _error;

        public FieldEditorViewModel(ContentStore store, RowDocument row, FieldSchema field,
            IReadOnlyList<string> enumOptions, IReadOnlyList<string> refOptions,
            Action<RowDocument> beforeChange, Action afterChange)
        {
            Store = store;
            Row = row;
            Field = field;
            EnumOptions = enumOptions;
            RefOptions = refOptions;
            _beforeChange = beforeChange;
            _afterChange = afterChange;
            RefreshFromRow();
        }

        public ContentStore Store { get; }
        public RowDocument Row { get; }
        public FieldSchema Field { get; }
        public IReadOnlyList<string> EnumOptions { get; }
        public IReadOnlyList<string> RefOptions { get; }
        public string Label => Field.Label;
        public string? Description => Field.Description;
        public string Group => Field.Group ?? "";

        public bool IsText => Field.Type is FieldType.String or FieldType.Int or FieldType.Fp32
            or FieldType.Json or FieldType.Object or FieldType.ObjectArray or FieldType.EnumArray
            or FieldType.RefArray or FieldType.StringArray or FieldType.IntArray;

        public bool IsMultiline => Field.Type is FieldType.Json or FieldType.Object
            or FieldType.ObjectArray or FieldType.EnumArray or FieldType.RefArray
            or FieldType.StringArray or FieldType.IntArray;

        public bool IsBool => Field.Type == FieldType.Bool;
        public bool IsEnum => Field.Type == FieldType.Enum;
        public bool IsRef => Field.Type == FieldType.Ref;
        public bool IsTextSingleLine => IsText && !IsMultiline;

        public string ValueText
        {
            get => _valueText;
            set
            {
                if (_valueText == value)
                    return;
                _valueText = value;
                OnPropertyChanged();
                ApplyText(value);
            }
        }

        public bool BoolValue
        {
            get => bool.TryParse(_valueText, out bool flag) && flag;
            set
            {
                _valueText = value ? "true" : "false";
                OnPropertyChanged(nameof(ValueText));
                OnPropertyChanged();
                ApplyText(_valueText);
            }
        }

        public string? SelectedEnum
        {
            get => _valueText;
            set => ApplySelection(value);
        }

        public string? SelectedRef
        {
            get => _valueText;
            set => ApplySelection(value);
        }

        private void ApplySelection(string? value)
        {
            if (value == null || value == _valueText)
                return;
            _valueText = value;
            OnPropertyChanged(nameof(ValueText));
            OnPropertyChanged(nameof(SelectedEnum));
            OnPropertyChanged(nameof(SelectedRef));
            ApplyText(value);
        }

        public string? Error
        {
            get => _error;
            private set
            {
                if (SetProperty(ref _error, value))
                    OnPropertyChanged(nameof(HasError));
            }
        }

        public bool HasError => !string.IsNullOrEmpty(_error);

        private void ApplyText(string text)
        {
            if (Row.Node == null)
                return;
            try
            {
                _beforeChange(Row);
                FieldValueCodec.SetText(Row.Node, Field, text);
                Error = null;
                Row.MarkDirty();
                _afterChange();
            }
            catch (Exception ex)
            {
                Error = ex.Message;
            }
        }

        public void RefreshFromRow()
        {
            string text = FieldValueCodec.GetText(Row.Node, Field);
            if (_valueText != text)
            {
                _valueText = text;
                OnPropertyChanged(nameof(ValueText));
            }
            OnPropertyChanged(nameof(BoolValue));
            OnPropertyChanged(nameof(SelectedEnum));
            OnPropertyChanged(nameof(SelectedRef));
        }
    }
}
