using System.Windows;
using System.Windows.Media;
using System.Globalization;
using JollyCircuitSimulator.ViewModels;

namespace JollyCircuitSimulator.Controls
{
    public sealed class Scope : FrameworkElement
    {
        public Scope() { Loaded += (_,_) => CompositionTarget.Rendering += Frame; Unloaded += (_,_) => CompositionTarget.Rendering -= Frame; }

        private long lastFrame;
        private void Frame(object? sender, EventArgs e)
        {
            long now=System.Environment.TickCount64;
            if(IsVisible && now-lastFrame>=50){lastFrame=now;InvalidateVisual();}
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,26,32)),null,new Rect(RenderSize));
            if(DataContext is not MainViewModel vm || ActualWidth<100 || ActualHeight<60)return;
            var colors=new[]{Brushes.LightGreen,Brushes.Gold,Brushes.DeepSkyBlue,Brushes.Violet};
            var channels=new[]{vm.Channel1,vm.Channel2,vm.Channel3,vm.Channel4};
            double left=65, width=ActualWidth-left-12, height=ActualHeight-24;
            void Text(string s,double x,double y,Brush b) => d.DrawText(new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),10,b,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));
            var samples=vm.Trace;
            for(int i=0;i<=10;i++)d.DrawLine(new Pen(Brushes.DarkSlateGray,0.6),new Point(left+width*i/10,0),new Point(left+width*i/10,height));
            if(samples.Count<2){Text("Run simulation to capture waveforms",left,12,Brushes.Gray);return;}
            double t1=samples[^1].Time,t0=Math.Max(samples[0].Time,t1-Math.Max(0.001,vm.Timebase));
            if(vm.TriggerMode!="Free run" && vm.Channel1!="None")
            {
                for(int i=samples.Count-2;i>0;i--)
                {
                    if(samples[i].Time>t1-vm.Timebase*0.8)continue;
                    if(!samples[i-1].Values.TryGetValue(vm.Channel1,out double a)||!samples[i].Values.TryGetValue(vm.Channel1,out double b))continue;
                    bool crossing=vm.TriggerMode=="Rising"?a<vm.TriggerLevel&&b>=vm.TriggerLevel:a>vm.TriggerLevel&&b<=vm.TriggerLevel;
                    if(crossing){t0=samples[i].Time;t1=t0+vm.Timebase;break;}
                }
            }
            for(int k=0;k<4;k++) {
                string channel=channels[k]; if(string.IsNullOrEmpty(channel)||channel=="None")continue;
                var points=samples.Where(s=>s.Time>=t0 && s.Time<=t1 && s.Values.ContainsKey(channel)).ToArray(); if(points.Length<2)continue;
                double factor=channel.EndsWith(" I")?1000:1; double max=Math.Max(1e-9,points.Max(s=>Math.Abs(s.Values[channel]*factor))); double manual=factor==1000?vm.CurrentScale:vm.VoltageScale; if(manual>0)max=manual; double band=height/4, center=band*(k+0.5);
                double rms=Math.Sqrt(points.Average(s=>Math.Pow(s.Values[channel]*factor,2))); double pp=points.Max(s=>s.Values[channel]*factor)-points.Min(s=>s.Values[channel]*factor); Text($"RMS {rms:G3}  pp {pp:G3}",left+5,band*k+2,colors[k]);
                Text(channel+" ±"+max.ToString("G3")+(factor==1000?"mA":"V"),2,center-8,colors[k]);
                d.DrawLine(new Pen(Brushes.DarkSlateGray,0.6),new Point(left,center),new Point(left+width,center));
                var geometry=new StreamGeometry(); using(var g=geometry.Open()){ for(int i=0;i<points.Length;i++){var p=new Point(left+width*(points[i].Time-t0)/(t1-t0),center-points[i].Values[channel]*factor/max*band*0.45); if(i==0)g.BeginFigure(p,false,false);else g.LineTo(p,true,false);}} d.DrawGeometry(null,new Pen(colors[k],1.4),geometry);
            }
            Text($"{t0:0.000} s",left,height+3,Brushes.Gray); Text($"{t1:0.000} s",left+width-55,height+3,Brushes.Gray);
        }
    }
}
