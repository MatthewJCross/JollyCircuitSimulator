using System.Windows;
using System.Windows.Media;

namespace JollyCircuitSimulator.Controls
{
    public sealed class ToolSymbol : FrameworkElement
    {
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(ToolSymbol), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
        public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            dc.PushTransform(new ScaleTransform(ActualWidth / 60, ActualHeight / 40));
            var brush = new SolidColorBrush(Color.FromRgb(91, 218, 156));
            var pen = new Pen(brush, 1.8);
            void Path(string data) => dc.DrawGeometry(null, pen, Geometry.Parse(data));
            void Circle(double x, double y, double r) => dc.DrawEllipse(null, pen, new Point(x, y), r, r);
            switch (Kind)
            {
                case "Select": Path("M19,5 L19,31 26,24 32,35 37,32 31,21 41,21 Z"); break;
                case "Wire": Path("M5,29 H25 V11 H55"); break;
                case "Fuse": case "Potentiometer": case "Resistor": Path("M3,20 H15 M15,12 H45 V28 H15 Z M45,20 H57"); if(Kind=="Fuse")Path("M15,20 H45"); if(Kind=="Potentiometer")Path("M30,2 V12 M25,6 L30,12 35,6"); break;
                case "Audio input": Path("M4,5 H38 V35 H4 Z M38,12 H56 M38,28 H56 M10,20 Q15,6 21,20 T32,20"); Circle(56,12,2); Circle(56,28,2); break;
                case "Speaker": Path("M3,34 H20 V28 M57,34 H40 V28 M20,28 H40 V20 H20 Z M26,20 V15 H34 V20 M26,15 L12,3 H48 L34,15 M12,3 V7 M48,3 V7 M12,31 H18 M15,28 V34 M43,31 H49"); break;
                case "Capacitor": Path("M3,20 H25 M25,7 V33 M35,7 V33 M35,20 H57"); break;
                case "Inductor": Path("M3,20 H10 Q15,2 20,20 Q25,2 30,20 Q35,2 40,20 Q45,2 50,20 H57"); break;
                case "Ground": Path("M30,3 V20 M14,20 H46 M20,26 H40 M26,32 H34"); break;
                case "Switch": Path("M3,20 H16 M44,20 H57 M16,20 L42,7"); Circle(16,20,2); Circle(44,20,2); break;
                case "Diode": case "LED": case "Zener":
                    Path("M3,20 H18 M18,9 L40,20 18,31 Z M40,9 V31 M40,20 H57");
                    if (Kind == "LED") Path("M25,8 L34,1 M29,1 H34 V6 M37,8 L46,1 M41,1 H46 V6");
                    if (Kind == "Zener") Path("M40,9 H46 M40,31 H34");
                    break;
                case "NPN": case "PNP":
                    Circle(30,20,16); Path("M3,20 H23 M23,9 V31 M23,14 L40,5 V1 M23,26 L40,35 V39");
                    Path(Kind == "NPN" ? "M32,35 H40 L36,27" : "M31,23 L25,27 26,34"); break;
                case "MOSFET": Path("M3,20 H19 M19,8 V32 M25,8 V15 M25,17 V23 M25,25 V32 M25,11 H42 V1 M25,29 H42 V39 M25,20 H42 V29 M33,16 L25,20 33,24"); break;
                case "Op-amp":
                    Path("M17,5 V35 L47,20 Z M3,12 H17 M3,28 H17 M47,20 H57 M29,11 V1 M29,29 V39 M20,12 H26 M23,9 V15 M20,28 H26"); break;
                default:
                    Circle(30,20,15); Path("M3,20 H15 M45,20 H57");
                    switch (Kind)
                    {
                        case "Variable supply": case "DC voltage": Path("M20,20 H28 M24,16 V24 M33,20 H41"); break;
                        case "DC current": Path("M20,20 H40 M34,14 L40,20 34,26"); break;
                        case "AC voltage": Path("M19,20 Q24,5 30,20 T41,20"); break;
                        case "Lamp": Path("M20,10 L40,30 M20,30 L40,10"); break;
                        case "Pulse": Path("M19,26 H24 V14 H36 V26 H41"); break;
                        case "AC voltmeter": case "DC voltmeter": case "Voltmeter": Path("M23,12 L30,28 37,12"); break;
                        case "AC ammeter": case "DC ammeter": case "Ammeter": Path("M22,28 L30,12 38,28 M25,22 H35"); break;
                    }
                    if(Kind.StartsWith("AC ") && Kind.EndsWith("meter")) Path("M23,5 Q26,1 30,5 T37,5");
                    if(Kind.StartsWith("DC ") && Kind.EndsWith("meter")) Path("M24,5 H36 M24,8 H28 M32,8 H36");
                    break;
            }
            dc.Pop();
        }
    }
}
