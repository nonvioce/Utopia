using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DataEditor.App.Controls
{
    public partial class FieldEditorView : UserControl
    {
        public FieldEditorView()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }
    }
}
