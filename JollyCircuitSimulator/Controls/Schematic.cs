using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Diagnostics;
using System.ComponentModel;
using JollyCircuitSimulator.Models;
using JollyCircuitSimulator.ViewModels;
using System.Globalization;

namespace JollyCircuitSimulator.Controls
{
    public class Schematic : FrameworkElement
    {
        private MainViewModel? Vm => DataContext as MainViewModel;
        private Node? start;
        private Point mouse,pan;
        private Point? panStart;
        private Part? drag;
        private Point dragAnchor;
        private Vector DragDelta => new(Math.Round((mouse.X-dragAnchor.X)/zoom/20)*20,Math.Round((mouse.Y-dragAnchor.Y)/zoom/20)*20);
        private string? preview;
        private Wire? wireDrag;
        private double zoom = 1;
        private readonly DrawingVisual particles = new();
        private readonly List<FlowPath> paths = new();
        private readonly Stopwatch clock = new();
        private MainViewModel? subscribed;
        private TimeSpan? lastFrame;
        private double fpsTime;
        private int frames;
        private bool rendering;
        private static readonly Brush Yellow = BrushOf("#FFE16A");
        private sealed class FlowPath(Point a, Point b, double current, double offset)
        {
            public Point A = a;
            public Point B = b;
            public double Current = current;
            public double Offset = offset;
            public double Phase;
        }

        public Schematic()
        {
            ClipToBounds = true;
            Focusable = true;
            AllowDrop = true;
            AddVisualChild(particles);
            Loaded += (_, _) => { Attach(); InvalidateVisual(); ViewChanged?.Invoke(); };
            SizeChanged += (_, _) => ViewChanged?.Invoke();
            Unloaded += (_, _) => { Detach(); StopRendering(); };
            DataContextChanged += (_, _) => { if (IsLoaded) Attach(); InvalidateVisual(); };
        }

        public event Action? ViewChanged;
        public Point ViewOffset => new(-pan.X, -pan.Y);

        private Rect CircuitBounds()
        {
            if (Vm is not MainViewModel vm) return new Rect(0, 0, 200, 200);
            var nodes = vm.Circuit.Parts.SelectMany(p => p.Terminals()).Concat(vm.Circuit.Wires.SelectMany(w => new[] { w.A, w.B })).ToArray();
            if (nodes.Length == 0) return new Rect(0, 0, 200, 200);
            return new Rect(new Point(nodes.Min(n => n.X) - 100, nodes.Min(n => n.Y) - 100), new Point(nodes.Max(n => n.X) + 100, nodes.Max(n => n.Y) + 100));
        }

        public Rect NavigationBounds()
        {
            var b = CircuitBounds(); var offset = ViewOffset;
            double left = Math.Min(offset.X, Math.Min(0, b.Left * zoom)), top = Math.Min(offset.Y, Math.Min(0, b.Top * zoom));
            double right = Math.Max(offset.X, Math.Max(0, b.Right * zoom - ActualWidth)), bottom = Math.Max(offset.Y, Math.Max(0, b.Bottom * zoom - ActualHeight));
            return new Rect(new Point(left, top), new Point(right, bottom));
        }

        public void SetViewOffset(Point offset) { pan = new Point(-offset.X, -offset.Y); InvalidateVisual(); ViewChanged?.Invoke(); }

        public void FitCircuit()
        {
            var b = CircuitBounds(); zoom = Math.Clamp(Math.Min(ActualWidth / b.Width, ActualHeight / b.Height), .25, 4);
            pan = new Point((ActualWidth - b.Width * zoom) / 2 - b.X * zoom, (ActualHeight - b.Height * zoom) / 2 - b.Y * zoom);
            InvalidateVisual(); ViewChanged?.Invoke();
        }

        public void ResetView() { zoom = 1; SetViewOffset(new Point(0, 0)); }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => index == 0 ? particles : throw new ArgumentOutOfRangeException(nameof(index));

        private void Attach()
        {
            Detach();
            subscribed = Vm;
            if (subscribed != null) subscribed.PropertyChanged += Changed;
            UpdateRendering();
        }

        private void Detach()
        {
            if (subscribed != null) subscribed.PropertyChanged -= Changed;
            subscribed = null;
        }

        private void Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.FrameRate) || e.PropertyName == nameof(MainViewModel.Electron)) return;
            if(Vm?.CanEdit==false){start=null;drag=null;wireDrag=null;preview=null;}
            InvalidateVisual();
            UpdateRendering();
            if (Vm?.CanEdit == true) ViewChanged?.Invoke();
        }

        private void UpdateRendering()
        {
            if (Vm?.Result == null) { StopRendering(); return; }
            if (rendering || !IsLoaded) return;
            rendering = true;
            clock.Restart();
            lastFrame = null;
            fpsTime = 0;
            frames = 0;
            CompositionTarget.Rendering += RenderFrame;
        }

        private void StopRendering()
        {
            if (rendering) CompositionTarget.Rendering -= RenderFrame;
            rendering = false;
            clock.Stop();
            using (particles.RenderOpen()) { }
            Vm?.SetFrameRate(0);
        }

        private void RenderFrame(object? sender, EventArgs e)
        {
            if (Vm?.Result == null) { StopRendering(); return; }
            if (e is not RenderingEventArgs frame || lastFrame == frame.RenderingTime) return;
            lastFrame = frame.RenderingTime;
            double elapsed = clock.Elapsed.TotalSeconds;
            clock.Restart();
            fpsTime += elapsed;
            frames++;
            if (fpsTime >= 0.5) { Vm.SetFrameRate(frames / fpsTime); fpsTime = 0; frames = 0; }
            double dt = Math.Min(elapsed, 0.1);
            using var d = particles.RenderOpen();
            d.PushTransform(new TranslateTransform(pan.X, pan.Y));
            d.PushTransform(new ScaleTransform(zoom, zoom));
            foreach (var path in paths)
            {
                Vector v = path.B - path.A;
                double len = v.Length;
                double speed = Math.Clamp(Math.Abs(path.Current) * 6500, 8, 240) * Math.Sign(path.Current) * (Vm.Electron ? -1 : 1);
                path.Phase = (path.Phase + dt * speed) % 20;
                double offset = ((path.Phase - path.Offset) % 20 + 20) % 20;
                for (double k = offset; k < len; k += 20) d.DrawEllipse(Yellow, null, path.A + v * (k / len), 2.5, 2.5);
            }
            d.Pop();
            d.Pop();
        }

        private Node Target(Point p)
        {
            var world=new Point((p.X-pan.X)/zoom,(p.Y-pan.Y)/zoom);
            var nodes=Vm?.Circuit.Parts.SelectMany(x=>x.Terminals()).Concat(Vm.Circuit.Wires.SelectMany(w=>new[]{w.A,w.B})).Distinct();
            var nearest=nodes?.OrderBy(n=>(P(n)-world).Length).FirstOrDefault();
            return nearest!=null && (P(nearest)-world).Length*zoom<=12?nearest:Snap(p);
        }
        protected override void OnDragOver(DragEventArgs e)
        {
            if(Vm?.CanEdit!=true){e.Effects=DragDropEffects.None;e.Handled=true;return;}
            preview=e.Data.GetData("CircuitComponent") as string; mouse=e.GetPosition(this); e.Effects=preview!=null?DragDropEffects.Copy:DragDropEffects.None; e.Handled=true; InvalidateVisual();
        }
        protected override void OnDragLeave(DragEventArgs e) { preview=null; InvalidateVisual(); }
        protected override void OnDrop(DragEventArgs e)
        {
            if(Vm is MainViewModel vm && vm.CanEdit && e.Data.GetData("CircuitComponent") is string kind && vm.Tools.Contains(kind) && kind!="Select" && kind!="Wire") { var a=Snap(e.GetPosition(this)); vm.Tool=kind; vm.AddPart(a,kind=="Ground"?a:new Node(a.X+80,a.Y)); vm.Tool="Select"; vm.Select(vm.Circuit.Parts.Last()); Focus(); }
            preview=null; e.Handled=true; InvalidateVisual();
        }
        private Node Snap(Point p)=>new((int)Math.Round((p.X-pan.X)/zoom/20)*20,(int)Math.Round((p.Y-pan.Y)/zoom/20)*20);
        private static Point P(Node n)=>new(n.X,n.Y);
        protected override void OnMouseWheel(MouseWheelEventArgs e) { var p=e.GetPosition(this); double z=Math.Clamp(zoom*(e.Delta>0?1.1:1/1.1),0.25,4); pan=new Point(p.X-(p.X-pan.X)*z/zoom,p.Y-(p.Y-pan.Y)*z/zoom);zoom=z; InvalidateVisual(); ViewChanged?.Invoke(); e.Handled=true; }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            InvalidateVisual(); Focus(); if(Vm is not MainViewModel vm)return; var p=e.GetPosition(this); var n=Target(p);
            if(e.ChangedButton==MouseButton.Middle){start=null;panStart=p;CaptureMouse();return;}
            if(!vm.CanEdit){if(e.ChangedButton==MouseButton.Left){var world=new Point((p.X-pan.X)/zoom,(p.Y-pan.Y)/zoom);var q=vm.Circuit.Parts.OrderBy(a=>PartDistance(world,a)).FirstOrDefault();if(q!=null && PartDistance(world,q)*zoom<=16){vm.Select(q);if(e.ClickCount==2 && q.Kind=="Switch")vm.ToggleSwitch(q);}else vm.Select(null);}e.Handled=true;return;}
            if(e.ChangedButton==MouseButton.Right){start=null; ShowMenu(vm,p); e.Handled=true; return;}
            if(e.ChangedButton!=MouseButton.Left)return;
            if(vm.Tool=="Select" || (vm.Tool!="Wire" && start==null && vm.Circuit.Parts.Any(q=>PartDistance(new Point((p.X-pan.X)/zoom,(p.Y-pan.Y)/zoom),q)*zoom<=16))) { var world=new Point((p.X-pan.X)/zoom,(p.Y-pan.Y)/zoom); var q=vm.Circuit.Parts.OrderBy(a=>PartDistance(world,a)).FirstOrDefault(); if(q!=null && PartDistance(world,q)*zoom<=16){vm.Select(q);if(e.ClickCount==2 && q.Kind=="Switch"){vm.ToggleSwitch(q);return;}drag=q;dragAnchor=p;mouse=p;start=n;CaptureMouse();e.Handled=true;}else { var w=vm.Circuit.Wires.OrderBy(w=>Distance(world,P(w.A),P(w.B))).FirstOrDefault(); if(w!=null && Distance(world,P(w.A),P(w.B))*zoom<=10){vm.SelectWire(w);wireDrag=w;start=n;CaptureMouse();}else vm.Select(null); }return; }
            if(vm.Tool=="Ground"){vm.AddPart(n,n);return;}
            if(start==null){start=n;return;} var a=start; start=null;if(a==n)return;
            if(vm.Tool=="Wire") vm.Edit(()=>{vm.SplitAt(a);vm.SplitAt(n);vm.AddRoute(a,n);});
            else { var end=MainViewModel.ComponentEnd(a,n); if(end!=a) vm.AddPart(a,end); }
        }
        private void ShowMenu(MainViewModel vm, Point point)
        {
            var world=new Point((point.X-pan.X)/zoom,(point.Y-pan.Y)/zoom);
            var part=vm.Circuit.Parts.OrderBy(q=>PartDistance(world,q)).FirstOrDefault();
            var wire=vm.Circuit.Wires.OrderBy(q=>Distance(world,P(q.A),P(q.B))).FirstOrDefault();
            if(part!=null && PartDistance(world,part)*zoom<=15) vm.Select(part);
            else if(wire!=null && Distance(world,P(wire.A),P(wire.B))*zoom<=8) vm.SelectWire(wire);
            else vm.Select(null);
            var menu=new System.Windows.Controls.ContextMenu();
            void Item(string title,Action action){var item=new System.Windows.Controls.MenuItem{Header=title};item.Click+=(_,_)=>action();menu.Items.Add(item);}
            Item("Insert "+vm.LastComponent,()=>{var a=Snap(point);vm.Tool=vm.LastComponent;vm.AddPart(a,vm.Tool=="Ground"?a:new Node(a.X+80,a.Y));vm.Tool="Select";vm.Select(vm.Circuit.Parts.Last());});
            if(vm.Selected!=null) { Item("Rotate clockwise (R)",()=>vm.Rotate.Execute(null)); Item("Rotate anticlockwise (Shift+R)",()=>vm.RotateBack.Execute(null)); Item("Flip horizontally (H)",()=>vm.FlipHorizontal.Execute(null)); Item("Flip vertically (V)",()=>vm.FlipVertical.Execute(null)); }
            if(vm.Selected!=null || vm.SelectedWire!=null) Item(vm.Selected!=null?"Delete component":"Delete wire",()=>vm.Delete.Execute(null));
            menu.PlacementTarget=this; menu.IsOpen=true;
        }
        protected override void OnMouseMove(MouseEventArgs e){mouse=e.GetPosition(this);if(panStart is Point p){pan+=mouse-p;panStart=mouse;ViewChanged?.Invoke();} InvalidateVisual();}
        protected override void OnMouseUp(MouseButtonEventArgs e){mouse=e.GetPosition(this);if(drag is Part p && Vm is MainViewModel vm){var delta=DragDelta;if(delta.LengthSquared>0)vm.Edit(()=>{Node Move(Node n)=>new(n.X+(int)delta.X,n.Y+(int)delta.Y);var q=p with {A=Move(p.A),B=Move(p.B),C=p.C is Node gate?Move(gate):null,D=p.D is Node high?Move(high):null,E=p.E is Node low?Move(low):null};vm.ReplacePart(p,q);});drag=null;start=null;}if(wireDrag is Wire w && start is Node origin && Vm is MainViewModel model){var end=Snap(e.GetPosition(this)); if(end!=origin) model.Edit(()=>{var a=new Node(w.A.X+end.X-origin.X,w.A.Y+end.Y-origin.Y);var b=new Node(w.B.X+end.X-origin.X,w.B.Y+end.Y-origin.Y);model.Circuit.Wires.Remove(w);model.AddRoute(w.A,a);model.AddRoute(a,b);model.AddRoute(b,w.B);model.SelectWire(new Wire(a,b));});}if(wireDrag!=null)start=null;wireDrag=null;panStart=null;ReleaseMouseCapture();InvalidateVisual();}
        protected override void OnKeyDown(KeyEventArgs e){if(e.Key==Key.Escape){start=null;drag=null;wireDrag=null;panStart=null;ReleaseMouseCapture();InvalidateVisual();}if(e.Key==Key.Delete)Vm?.Delete.Execute(null);if(e.Key==Key.R){if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))Vm?.RotateBack.Execute(null);else Vm?.Rotate.Execute(null);e.Handled=true;}if(e.Key==Key.H){Vm?.FlipHorizontal.Execute(null);e.Handled=true;}if(e.Key==Key.V){Vm?.FlipVertical.Execute(null);e.Handled=true;}}
        private static bool LargeSource(string kind) => kind is "AC voltage" or "DC voltage" or "DC current" or "Pulse voltage" or "Variable supply";

        private static double SourceRadius(double length) => Math.Min(38, length * .46);

        private double PartDistance(Point point, Part part)
        {
            Point a=P(part.A), b=P(part.B);
            double distance=Distance(point,a,b);
            Vector axis=b-a;
            if(part.Kind=="Op-amp" && part.C is Node output) return Math.Min(distance,Distance(point,a+axis/2,P(output)));
            if(LargeSource(part.Kind)||MainViewModel.IsMeter(part.Kind)) return Math.Min(distance,Math.Max(0,(point-(a+axis/2)).Length-SourceRadius(axis.Length)));
            if(part.Kind is not ("Speaker" or "Audio input") || axis.Length<1) return distance;
            axis.Normalize();
            Vector front=new Vector(axis.Y,-axis.X)*(part.Mirrored?-1:1);
            Point mid=a+(b-a)/2;
            return Math.Min(distance,Distance(point,mid,mid+front*44));
        }

        private static double Distance(Point p,Point a,Point b){var v=b-a;double t=v.LengthSquared==0?0:Math.Clamp(Vector.Multiply(p-a,v)/v.LengthSquared,0,1);return (p-(a+t*v)).Length;}
        private static Brush BrushOf(string s) { var brush=(Brush)new BrushConverter().ConvertFromString(s)!; brush.Freeze(); return brush; }
        protected override void OnRender(DrawingContext d)
        {
            var previous = paths.GroupBy(p => (p.A,p.B)).ToDictionary(g => g.Key, g => g.First().Phase); paths.Clear();
            d.DrawRectangle(BrushOf("#121A20"),null,new Rect(RenderSize)); if(Vm is not MainViewModel vm)return;
            d.PushTransform(new TranslateTransform(pan.X,pan.Y));d.PushTransform(new ScaleTransform(zoom,zoom));
            var green=BrushOf("#5BDA9C");var pen=new Pen(green,2);var yellow=BrushOf("#FFE16A");var grid=BrushOf("#384650");
            for(double x=Math.Floor(-pan.X/zoom/20)*20;x<(ActualWidth-pan.X)/zoom;x+=20)for(double y=Math.Floor(-pan.Y/zoom/20)*20;y<(ActualHeight-pan.Y)/zoom;y+=20)d.DrawEllipse(grid,null,new Point(x,y),0.8,0.8);
            void Text(string s,Point p,Brush? b=null){d.DrawText(new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,b??Brushes.Gainsboro,VisualTreeHelper.GetDpi(this).PixelsPerDip),p);}
            void Flow(Point a, Point b, double current, double offset = 0)
            {
                if (!double.IsFinite(current) || Math.Abs(current) < 1e-5 || a == b) return;
                var path = new FlowPath(a, b, current, offset);
                if (previous.TryGetValue((a,b), out double phase)) path.Phase = phase;
                paths.Add(path);
            }
            foreach(var w in vm.Circuit.Wires){d.DrawLine(vm.CanEdit && w==vm.SelectedWire?new Pen(Brushes.DeepSkyBlue,3):pen,P(w.A),P(w.B));if(vm.Result?.Flows.TryGetValue(w,out double i)==true)Flow(P(w.A),P(w.B),i);}
            foreach(var original in vm.Circuit.Parts){var p=original; if(original==drag){var delta=DragDelta; Node Move(Node n)=>new(n.X+(int)delta.X,n.Y+(int)delta.Y); p=original with {A=Move(original.A),B=Move(original.B),C=original.C is Node c?Move(c):null,D=original.D is Node high?Move(high):null,E=original.E is Node low?Move(low):null};} var a=P(p.A);var b=P(p.B);var v=b-a;double len=v.Length;var mid=a+v/2;var localPen=new Pen(vm.CanEdit && original==vm.Selected?Brushes.DeepSkyBlue:green,2);if(p.Kind=="Ground"){d.PushTransform(new RotateTransform(p.GroundAngle,a.X,a.Y));d.DrawLine(localPen,a,a+new Vector(0,12));for(int k=0;k<3;k++)d.DrawLine(localPen,a+new Vector(-12+k*4,12+k*5),a+new Vector(12-k*4,12+k*5));d.Pop();continue;}if(p.Kind=="Transformer" && p.C is Node sa && p.D is Node sb)
                {
                    Point c=P(sa), e=P(sb); Vector axis=b-a, across=c-a;
                    for(int k=0;k<4;k++){Point l=a+axis*((k+.5)/4), rr=c+(e-c)*((k+.5)/4); d.DrawEllipse(null,localPen,l,8,axis.Length/8); d.DrawEllipse(null,localPen,rr,8,(e-c).Length/8);}
                    d.DrawLine(localPen,a+across*.45,b+across*.45); d.DrawLine(localPen,a+across*.55,b+across*.55); Text(p.Name+" 230:55 V",a+new Vector(0,-18)); continue;
                }
                if(p.Kind=="CV/CC regulator" && p.C is Node input && p.D is Node cv && p.E is Node cc)
                {
                    Point center=a+new Vector(-65,0); d.DrawRectangle(null,localPen,new Rect(center.X-45,center.Y-25,90,50)); d.DrawLine(localPen,P(input),center+new Vector(-45,0)); d.DrawLine(localPen,center+new Vector(45,0),a); d.DrawLine(localPen,P(cv),center+new Vector(-20,25)); d.DrawLine(localPen,P(cc),center+new Vector(20,25)); d.DrawLine(localPen,b,center+new Vector(0,25)); Text("CV/CC",center+new Vector(-23,-17)); Text(p.Name,center+new Vector(-15,0)); continue;
                }
                if(p.Kind=="Op-amp" && p.C is Node output && p.D is Node highPin && p.E is Node lowPin)
                {
                    Point o=P(output), center=a+v/2; Vector forward=o-center; Point left1=a+forward*.25,left2=b+forward*.25,tip=center+forward*.75;
                    d.DrawLine(localPen,a,left1); d.DrawLine(localPen,b,left2); d.DrawLine(localPen,left1,left2); d.DrawLine(localPen,left1,tip); d.DrawLine(localPen,left2,tip); d.DrawLine(localPen,tip,o);
                    d.DrawLine(localPen,P(highPin),left1+(tip-left1)*.35); d.DrawLine(localPen,P(lowPin),left2+(tip-left2)*.35);
                    Text("+",left1+new Vector(3,-14)); Text("−",left2+new Vector(3,-14)); Text("V+",P(highPin)+new Vector(4,-14)); Text("V−",P(lowPin)+new Vector(4,0)); Text(p.Name,center+forward*.4); if(vm.Result!=null)Text($"{vm.Result.Voltages.GetValueOrDefault(output):F3} V",o+new Vector(4,4),yellow); continue;
                }if(len==0)continue;
                d.PushTransform(new TranslateTransform(a.X,a.Y));d.PushTransform(new RotateTransform(Math.Atan2(v.Y,v.X)*180/Math.PI));double h=len/2,r=(LargeSource(p.Kind)||MainViewModel.IsMeter(p.Kind))?SourceRadius(len):Math.Min(22,len/3);if(p.Kind is "Speaker" or "Audio input" or "Switch" or "Potentiometer")d.PushTransform(new ScaleTransform(1,p.Mirrored?-1:1));if(p.Kind!="Audio input"){d.DrawLine(localPen,new Point(0,0),new Point(h-r,0));d.DrawLine(localPen,new Point(h+r,0),new Point(len,0));}
                if(p.Kind=="LED")
                {
                    double current=vm.Result?.Currents.GetValueOrDefault(p.Name)??0;
                    double brightness=Math.Clamp((current-1e-5)/0.02,0,1);
                    Color color=(Color)ColorConverter.ConvertFromString(p.LedColor switch { "Yellow"=>"#FFE040", "Green"=>"#39FF65", "Blue"=>"#4488FF", "White"=>"#FFFFFF", "Orange"=>"#FF9933", _=>"#FF4040" });
                    var glow=new RadialGradientBrush(Color.FromArgb((byte)(brightness*220),color.R,color.G,color.B),Colors.Transparent);
                    d.DrawEllipse(glow,null,new Point(h,0),r+22,r+22);
                    var body=new StreamGeometry();
                    using(var ctx=body.Open()){ctx.BeginFigure(new Point(h-r,-12),true,true);ctx.LineTo(new Point(h+r,0),true,false);ctx.LineTo(new Point(h-r,12),true,false);}
                    var fill=new SolidColorBrush(Color.FromArgb((byte)(30+225*brightness),color.R,color.G,color.B));
                    d.DrawGeometry(fill,localPen,body);
                    var emission=new Pen(new SolidColorBrush(brightness>0?color:Colors.DarkSlateGray),2);
                    for(int k=0;k<2;k++){double x=h-4+k*12;d.DrawLine(emission,new Point(x,-15),new Point(x+10,-25));d.DrawLine(emission,new Point(x+10,-25),new Point(x+4,-25));d.DrawLine(emission,new Point(x+10,-25),new Point(x+10,-19));}
                } if(p.Kind=="Capacitor"){d.DrawLine(localPen,new Point(h-r,0),new Point(h-5,0));d.DrawLine(localPen,new Point(h+5,0),new Point(h+r,0));d.DrawLine(localPen,new Point(h-5,-14),new Point(h-5,14));d.DrawLine(localPen,new Point(h+5,-14),new Point(h+5,14));}else if(p.Kind=="Inductor"){for(int k=0;k<4;k++)d.DrawEllipse(null,localPen,new Point(h-r+(k+0.5)*r/2,0),r/4,8);}else if(p.Kind is "Diode" or "LED" or "Zener"){d.DrawLine(localPen,new Point(h-r,-12),new Point(h+r,0));d.DrawLine(localPen,new Point(h-r,12),new Point(h+r,0));d.DrawLine(localPen,new Point(h-r,-12),new Point(h-r,12));d.DrawLine(localPen,new Point(h+r,-13),new Point(h+r,13));}else if(p.C!=null && p.Kind!="Potentiometer"){d.DrawEllipse(null,localPen,new Point(h,0),r,r); double side = p.C is Node g && Vector.Multiply(P(g)-mid,new Vector(-v.Y,v.X))<0?-1:1; double y=side*8; d.DrawLine(localPen,new Point(h-r,0),new Point(h-7,y)); d.DrawLine(localPen,new Point(h+r,0),new Point(h+7,y)); d.DrawLine(localPen,new Point(h-10,y),new Point(h+10,y)); if(p.Kind=="MOSFET")d.DrawLine(localPen,new Point(h-10,y+side*5),new Point(h+10,y+side*5)); else { var tip=p.Kind=="NPN"?new Point(h+r-4,0):new Point(h+7,y); d.DrawLine(localPen,tip,new Point(tip.X+(p.Kind=="NPN"?-8:8),tip.Y)); d.DrawLine(localPen,tip,new Point(tip.X,tip.Y+side*7)); }}else if(p.Kind is "Resistor" or "Fuse" or "Potentiometer"){d.DrawRectangle(null,localPen,new Rect(h-r,-8,2*r,16));if(p.Kind=="Fuse")d.DrawLine(localPen,new Point(h-r,0),new Point(h+r,0));}else if(p.Kind=="Audio input")
                {
                    double inset=len*.2;
                    d.DrawLine(localPen,new Point(0,0),new Point(0,-20));
                    d.DrawLine(localPen,new Point(0,-20),new Point(inset,-20));
                    d.DrawLine(localPen,new Point(len,0),new Point(len,-20));
                    d.DrawLine(localPen,new Point(len,-20),new Point(len-inset,-20));
                    d.DrawRectangle(null,localPen,new Rect(inset,-62,len-2*inset,54));
                    var wave=new StreamGeometry();
                    using(var ctx=wave.Open()){ctx.BeginFigure(new Point(inset+4,-35),false,false);ctx.QuadraticBezierTo(new Point(h-8,-55),new Point(h,-35),true,false);ctx.QuadraticBezierTo(new Point(h+8,-15),new Point(len-inset-4,-35),true,false);}
                    d.DrawGeometry(null,localPen,wave);
                    d.DrawEllipse(Brushes.IndianRed,null,new Point(0,0),3,3);
                    d.DrawEllipse(Brushes.Gainsboro,null,new Point(len,0),3,3);
                }else if(p.Kind=="Speaker")
                {
                    var stats=vm.SpeakerStats(p);
                    double level=vm.Result!=null && double.IsFinite(stats.Db)?Math.Clamp((stats.Db-30)/80,0,1):0;
                    double motion=level*3*Math.Sin(Environment.TickCount64*0.025);
                    double t=Math.Min(12,r*.55);
                    void Line(double x1,double y1,double x2,double y2)=>d.DrawLine(localPen,new Point(h+x1,y1),new Point(h+x2,y2));
                    // Both electrical terminals are on the rear of the magnet, with the cone facing away.
                    Line(-r,0,-t,0);
                    Line(t,0,r,0);
                    Line(-t,0,-t,-8);
                    Line(t,0,t,-8);
                    d.DrawRectangle(BrushOf("#26343C"),localPen,new Rect(h-t,-18,2*t,10));
                    d.DrawRectangle(BrushOf("#26343C"),localPen,new Rect(h-6,-24,12,6));
                    Line(-6,-24,-r,-42-motion);
                    Line(6,-24,r,-42-motion);
                    Line(-r,-42-motion,r,-42-motion);
                    Line(-r,-42-motion,-r,-36-motion);
                    Line(r,-42-motion,r,-36-motion);
                    d.DrawEllipse(Brushes.IndianRed,null,new Point(h-t,0),2.8,2.8);
                    d.DrawEllipse(Brushes.Gainsboro,null,new Point(h+t,0),2.8,2.8);
                    Text("+",new Point(h-t-10,3),Brushes.IndianRed);
                    Text("−",new Point(h+t+3,3));
                    for(int k=0;k<3;k++)
                    {
                        double y=-49-k*7-motion;
                        double width=10+k*5;
                        var wave=new Pen(new SolidColorBrush(Color.FromArgb((byte)(level*220),91,218,156)),1.4);
                        var geometry=new StreamGeometry();
                        using(var ctx=geometry.Open())
                        {
                            ctx.BeginFigure(new Point(h-width,y+3),false,false);
                            ctx.QuadraticBezierTo(new Point(h,y-5),new Point(h+width,y+3),true,false);
                        }
                        d.DrawGeometry(null,wave,geometry);
                    }
                }else if(p.Kind=="Lamp"){double power=vm.Result is null?0:Math.Abs(vm.Result.Currents.GetValueOrDefault(p.Name)*(vm.Result.Voltages.GetValueOrDefault(p.A)-vm.Result.Voltages.GetValueOrDefault(p.B)));d.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(power*180,0,220),255,210,70)),localPen,new Point(h,0),r,r);d.DrawLine(localPen,new Point(h-r*.7,-r*.7),new Point(h+r*.7,r*.7));d.DrawLine(localPen,new Point(h-r*.7,r*.7),new Point(h+r*.7,-r*.7));}else if(p.Kind=="Switch")d.DrawLine(localPen,new Point(h-r,0),new Point(h+r,p.Value==0?-14:0));else if(LargeSource(p.Kind)||MainViewModel.IsMeter(p.Kind)){d.DrawEllipse(BrushOf("#121A20"),localPen,new Point(h,0),r,r);}else {d.DrawEllipse(null,localPen,new Point(h,0),r,r);Text(p.Kind switch {"DC voltage" or "Variable supply"=>"+ −","AC voltage" or "Audio input"=>"~","DC current"=>"→","Ammeter"=>"A",_=>"V"},new Point(h-10,-9));}if(p.Kind is "Speaker" or "Audio input" or "Switch" or "Potentiometer")d.Pop();d.Pop();d.Pop();if(p.Kind=="Audio input"){Text("+",a+new Vector(5,-15),Brushes.IndianRed);Text("−",b+new Vector(5,-15));}if(p.C is Node gate){var direction=P(gate)-mid; direction.Normalize(); var tip=mid+direction*(p.Kind=="MOSFET"?13:8); d.DrawLine(localPen,P(gate),tip); if(p.Kind=="Potentiometer"){var normal=new Vector(-direction.Y,direction.X); d.DrawLine(localPen,tip,tip+direction*8+normal*5); d.DrawLine(localPen,tip,tip+direction*8-normal*5); }}if(MainViewModel.IsMeter(p.Kind))
                {
                    void MeterText(string value,Point center,double size,Brush brush,double angle=0){var t=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);if(t.Width>r*1.75)t.SetFontSize(size*r*1.75/t.Width);d.PushTransform(new RotateTransform(angle,center.X,center.Y));d.DrawText(t,new Point(center.X-t.Width/2,center.Y-t.Height/2));d.Pop();}
                    double angle=Math.Atan2(v.Y,v.X)*180/Math.PI; var axis=v/len; var normal=new Vector(-axis.Y,axis.X);
                    if(!MainViewModel.IsAcMeter(p.Kind)){MeterText("+",mid-axis*(r+8)-normal*10,13,Brushes.Gainsboro,angle);MeterText("−",mid+axis*(r+8)-normal*10,13,Brushes.Gainsboro,angle);}
                    string symbol=(MainViewModel.IsVoltageMeter(p.Kind)?"V":"A")+(MainViewModel.IsAcMeter(p.Kind)?" ~":" ⎓");
                    if(vm.CanEdit)MeterText(symbol,mid,20,Brushes.Gainsboro,angle);else {MeterText(vm.MeterReading(p),mid,17,yellow);MeterText(MainViewModel.IsAcMeter(p.Kind)?"AC RMS":"DC",mid+new Vector(0,r*.58),10,Brushes.Gainsboro);}
                    MeterText(p.Name,mid+new Vector(0,-r-10),12,Brushes.Gainsboro);
                }
                else if(LargeSource(p.Kind))
                {
                    void Center(string value,double y,double size,Brush brush)
                    {
                        var t=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                        if(t.Width>r*1.65) t.SetFontSize(size*r*1.65/t.Width);
                        d.DrawText(t,new Point(mid.X-t.Width/2,mid.Y+y-t.Height/2));
                    }
                    double scale=r/38;
                    if(p.Kind=="AC voltage")
                    {
                        Point Wave(double t)=>mid+new Vector((t-.5)*42*scale,(-17-7*Math.Sin(t*2*Math.PI))*scale);
                        for(int k=0;k<32;k++) d.DrawLine(localPen,Wave(k/32.0),Wave((k+1)/32.0));
                    }
                    else Center(p.Kind=="DC current"?"→":p.Kind=="Pulse voltage"?"▔▁":"+  −",-17*scale,14*scale,localPen.Brush);
                    Center($"{p.Value:G6} {(p.Kind=="DC current"?"A":"V")}",2*scale,16*scale,Brushes.Gainsboro);
                    if(p.Kind is "AC voltage" or "Pulse voltage") Center($"{p.Frequency:G6} Hz",19*scale,11*scale,Brushes.Gainsboro);
                    else if(p.Kind=="Variable supply") Center($"{p.CurrentLimit:G} A max",19*scale,10*scale,Brushes.Gainsboro);
                    Center(p.Name,-r-10,12,Brushes.Gainsboro);
                }
                else Text(p.Kind is "Voltmeter" or "Ammeter"?p.Name:$"{p.Name}  {p.Value:G6} { (p.Kind is "Resistor" or "Speaker"?"Ω":p.Kind is "DC voltage" or "AC voltage" or "Audio input"?"V":p.Kind=="Capacitor"?"F":p.Kind=="Inductor"?"H":"")}",p.Kind is "Speaker" or "Audio input"?mid+new Vector(-v.Y,v.X)*(30/len)+new Vector(-15,-8):mid+new Vector(10,-28));if(original!=drag && vm.Result?.Currents.TryGetValue(p.Name,out double i)==true){if(p.Kind!="LED" || i>1e-5){Flow(a,a+v*((h-r)/len),i);Flow(a+v*((h+r)/len),b,i,h+r);}if(!MainViewModel.IsMeter(p.Kind))Text(p.Kind=="Voltmeter"?$"{vm.Result.Voltages[p.A]-vm.Result.Voltages[p.B]:0.000} V":$"{i*1000:0.00} mA",LargeSource(p.Kind)?mid+new Vector(-15,r+4):p.Kind=="Speaker"?mid+new Vector(-v.Y,v.X)*(48/len)+new Vector(-15,-8):mid+new Vector(10,12),yellow);} }
            foreach(var n in vm.Circuit.Wires.SelectMany(w=>new[]{w.A,w.B}).Concat(vm.Circuit.Parts.SelectMany(p=>new[]{p.A,p.B})).GroupBy(n=>n).Where(g=>g.Count()>=3))d.DrawEllipse(green,null,P(n.Key),3.5,3.5);
            if(start is Node s && drag==null && wireDrag==null){var b=Target(mouse);var ghostPen=new Pen(Brushes.Gray,1); if(vm.Tool=="Wire"){var corner=MainViewModel.RouteCorner(s,b);d.DrawLine(ghostPen,P(s),P(corner));d.DrawLine(ghostPen,P(corner),P(b));}else d.DrawLine(ghostPen,P(s),P(MainViewModel.ComponentEnd(s,b)));}
            var target=Target(mouse); if(vm.Tool=="Wire") d.DrawEllipse(null,new Pen(Brushes.Gold,1.5),P(target),6,6);
            if(preview!=null){var a=Snap(mouse); var b=new Node(a.X+80,a.Y); var ghost=new Pen(Brushes.LightSkyBlue,2); d.DrawLine(ghost,P(a),P(b)); d.DrawRectangle(BrushOf("#223D50"),ghost,new Rect(a.X+20,a.Y-10,40,20)); Text(preview,new Point(a.X,a.Y-30));}
            if(drag!=null){var delta=DragDelta; foreach(var n in drag.Terminals().Distinct()) if(vm.Circuit.Wires.Any(w=>w.A==n||w.B==n)||vm.Circuit.Parts.Any(p=>p!=drag&&p.Terminals().Contains(n))) {var end=new Node(n.X+(int)delta.X,n.Y+(int)delta.Y);var corner=MainViewModel.RouteCorner(n,end);var ghost=new Pen(Brushes.LightSkyBlue,2);d.DrawLine(ghost,P(n),P(corner));d.DrawLine(ghost,P(corner),P(end));}}
            d.Pop();d.Pop();
        }
    }
}
