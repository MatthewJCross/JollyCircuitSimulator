using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;

namespace JollyCircuitSimulator.Controls
{
    public sealed class RotaryControl : RangeBase
    {
        private Point origin;
        private double initial;
        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d);
            double r=Math.Min(ActualWidth,ActualHeight)/2-5;
            if(r<=0)return;
            Point c=new(ActualWidth/2,ActualHeight/2);
            d.DrawEllipse(Brushes.SlateGray,new Pen(Brushes.LightSlateGray,1),c,r,r);
            double angle=(-225+270*(Value-Minimum)/Math.Max(0.0001,Maximum-Minimum))*Math.PI/180;
            Vector v=new(Math.Cos(angle),Math.Sin(angle));
            d.DrawLine(new Pen(Brushes.LightGreen,4),c+v*r*0.45,c+v*r*0.85);
        }

        protected override void OnValueChanged(double oldValue,double newValue) { base.OnValueChanged(oldValue,newValue); InvalidateVisual(); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { origin=e.GetPosition(this);initial=Value;CaptureMouse();e.Handled=true; }

        protected override void OnMouseMove(MouseEventArgs e) { if(IsMouseCaptured) SetCurrentValue(ValueProperty,Math.Clamp(initial+(origin.Y-e.GetPosition(this).Y)*(Maximum-Minimum)/200,Minimum,Maximum)); }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture();e.Handled=true; }

        protected override void OnMouseWheel(MouseWheelEventArgs e) { SetCurrentValue(ValueProperty,Math.Clamp(Value+Math.Sign(e.Delta)*SmallChange,Minimum,Maximum));e.Handled=true; }
    }
}
