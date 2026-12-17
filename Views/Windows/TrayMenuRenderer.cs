using System.Drawing;
using System.Windows.Forms;

namespace InputOS;

// Menu de la zone de notification aux couleurs de l'application (voir App.xaml).
internal sealed class TrayMenuRenderer() : ToolStripProfessionalRenderer(new Colors())
{
    private sealed class Colors : ProfessionalColorTable
    {
        private static readonly Color Panel = Color.FromArgb(0x2A, 0x18, 0x5C);
        private static readonly Color Hover = Color.FromArgb(0x55, 0x33, 0x96);
        private static readonly Color Border = Color.FromArgb(0x6B, 0x4E, 0xA8);

        public override Color ToolStripDropDownBackground => Panel;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Border;
        public override Color MenuItemSelected => Hover;
    }
}
