using System.Drawing;
using System.Windows.Forms;

namespace Naro
{
    internal sealed class TrayColors : ProfessionalColorTable
    {
        static readonly Color Hover = Color.FromArgb(43, 43, 49);
        public override Color ToolStripDropDownBackground { get { return Color.Black; } }
        public override Color ImageMarginGradientBegin { get { return Color.Black; } }
        public override Color ImageMarginGradientMiddle { get { return Color.Black; } }
        public override Color ImageMarginGradientEnd { get { return Color.Black; } }
        public override Color MenuItemSelected { get { return Hover; } }
        public override Color MenuItemBorder { get { return Hover; } }
        public override Color MenuBorder { get { return Hover; } }
        public override Color SeparatorDark { get { return Hover; } }
        public override Color SeparatorLight { get { return Color.Black; } }
        public override Color CheckBackground { get { return Color.Lavender; } }
        public override Color CheckSelectedBackground { get { return Color.Lavender; } }
    }
}
