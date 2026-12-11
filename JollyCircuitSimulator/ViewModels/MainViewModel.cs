using System.ComponentModel;
using System.Windows.Input;
using System.Text.Json;
using System.IO;
using Microsoft.Win32;
using JollyCircuitSimulator.Models;

namespace JollyCircuitSimulator.ViewModels
{
    public sealed class Command(Action action, Func<bool>? allowed = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { CommandManager.RequerySuggested += value; } remove { CommandManager.RequerySuggested -= value; } }
        public bool CanExecute(object? p) => allowed?.Invoke() ?? true;
        public void Execute(object? p) { if(CanExecute(p)) action(); }
    }
    public sealed class MainViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public Circuit Circuit { get; private set; } = new();
        public Result? Result { get; private set; }
        public string[] Tools { get; } = ["Select","Wire","DC voltage","DC current","Resistor","Switch","Ground","DC voltmeter","AC voltmeter","DC ammeter","AC ammeter","Capacitor","Inductor","Diode","LED","Zener","NPN","PNP","MOSFET","AC voltage","Pulse","Audio input","Variable supply","Lamp","Fuse","Potentiometer","Speaker","Op-amp"];
        private string tool="Select";
        public string LastComponent {get;private set;}="Resistor";
        public string Tool {get=>tool;set {tool=value; if(Tools.Contains(value) && value is not ("Select" or "Wire")) LastComponent=value;}}
        private bool showScope=true;
        public bool ShowScope {get=>showScope;set {if(showScope==value)return;showScope=value;PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(ShowScope)));}}
        public string PsuCurrentText {get=>PsuCurrent.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);set {if(!ParseEngineering(value,out double amps)||amps<0||amps>30)throw new ArgumentException("Enter a current between 0 and 30 A.");PsuCurrent=amps;}}
        public static bool IsMeter(string kind) => kind.EndsWith("meter",StringComparison.OrdinalIgnoreCase);
        public static bool IsAcMeter(string kind) => kind.StartsWith("AC ",StringComparison.Ordinal);
        public static bool IsVoltageMeter(string kind) => kind.EndsWith("voltmeter",StringComparison.OrdinalIgnoreCase);
        public string MeterReading(Part p)
        {
            string key=p.Name+(IsVoltageMeter(p.Kind)?" V":" I");
            double sum=0,squares=0; int count=0;
            if(Trace.Count>0) for(int j=Trace.Count-1;j>=0 && Trace[j].Time>Trace[^1].Time-0.2;j--) if(Trace[j].Values.TryGetValue(key,out double x)){sum+=x;squares+=x*x;count++;}
            if(count==0)return "—";
            double mean=sum/count, value=IsAcMeter(p.Kind)?Math.Sqrt(Math.Max(0,squares/count-mean*mean)):mean;
            string unit=IsVoltageMeter(p.Kind)?"V":"A";
            if(Math.Abs(value)>=1 || value==0)return $"{value:0.00} {unit}";
            if(Math.Abs(value)>=0.001)return $"{value*1000:0.00} m{unit}";
            return $"{value*1e6:0.00} µ{unit}";
        }
        public bool IsSpeaker => Selected?.Kind=="Speaker";
        public double SpeakerSensitivity {get=>Selected?.Sensitivity??88;set=>UpdateSpeaker(p=>p with {Sensitivity=value},value,40,130);}
        public double SpeakerRatedPower {get=>Selected?.RatedPower??20;set=>UpdateSpeaker(p=>p with {RatedPower=value},value,0.001,100000);}
        public double SpeakerDistance {get=>Selected?.Distance??1;set=>UpdateSpeaker(p=>p with {Distance=value},value,0.01,1000);}
        private void UpdateSpeaker(Func<Part,Part> update,double value,double min,double max)
        {
            if(!CanEdit || !IsSpeaker || Selected is not Part p || !double.IsFinite(value) || value<min || value>max)return;
            var q=update(p);
            Circuit.Parts[Circuit.Parts.IndexOf(p)]=q;
            Selected=q;
            speakerCache.Clear();
            Refresh();
        }
        private readonly Dictionary<Part,(double Vrms,double Irms,double Watts,double Peak,double Db,double Percent)> speakerCache = new();
        public (double Vrms,double Irms,double Watts,double Peak,double Db,double Percent) SpeakerStats(Part p)
        {
            if(Result==null)return (0,0,0,0,double.NegativeInfinity,0);
            if(!speakerCache.TryGetValue(p,out var stats))speakerCache[p]=stats=CalculateSpeakerStats(p);
            return stats;
        }

        private (double Vrms,double Irms,double Watts,double Peak,double Db,double Percent) CalculateSpeakerStats(Part p)
        {
            if(Result==null || Trace.Count==0)return (0,0,0,0,double.NegativeInfinity,0);
            double end=Trace[^1].Time;
            double v2=0,i2=0,power=0,peak=0;
            int count=0;
            for(int j=Trace.Count-1;j>=0 && Trace[j].Time>=end-0.2;j--)
            {
                var sample=Trace[j].Values;
                if(!sample.TryGetValue(p.Name+" V",out double v)||!sample.TryGetValue(p.Name+" I",out double i))continue;
                v2+=v*v; i2+=i*i; power+=v*i; peak=Math.Max(peak,v*i); count++;
            }
            if(count==0)return (0,0,0,0,double.NegativeInfinity,0);
            double watts=Math.Max(0,power/count);
            double acWatts=watts;
            // DC heats the coil but does not produce sustained sound.
            double mean=0;
            for(int j=Trace.Count-1;j>=0 && Trace[j].Time>=end-0.2;j--)mean+=Trace[j].Values.GetValueOrDefault(p.Name+" V");
            acWatts=Math.Max(0,(v2/count-Math.Pow(mean/count,2))/Math.Max(p.Value,1e-6));
            double db=acWatts>1e-12?p.Sensitivity+10*Math.Log10(acWatts)-20*Math.Log10(Math.Max(p.Distance,0.01)):double.NegativeInfinity;
            return (Math.Sqrt(v2/count),Math.Sqrt(i2/count),watts,peak,db,100*watts/Math.Max(p.RatedPower,0.001));
        }
        public string SpeakerReading
        {
            get
            {
                if(!IsSpeaker || Selected is not Part p || Result==null)return "Not simulated";
                var a=SpeakerStats(p);
                return $"{a.Vrms:F3} V RMS | {a.Irms:F3} A RMS\n{a.Watts:F3} W average | {a.Peak:F3} W peak\nPredicted SPL: {(double.IsFinite(a.Db)?a.Db.ToString("F1")+" dB":"Silent")}\nRated power: {a.Percent:F1}% {(a.Percent>100?"OVERLOAD":"")}";
            }
        }
        public bool IsPsu => Selected?.Kind=="Variable supply";
        public double PsuVoltage {get=>Selected?.Value??0;set=>AdjustPsu(p=>p with {Value=Math.Clamp(value,0,60)});}
        public double PsuCurrent {get=>Selected?.CurrentLimit??0;set=>AdjustPsu(p=>p with {CurrentLimit=Math.Clamp(value,0,30)});}
        public string PsuReading => IsPsu && Selected is Part p && Result is Result r && r.Voltages.ContainsKey(p.A) && r.Voltages.ContainsKey(p.B) ? $"{r.Voltages[p.A]-r.Voltages[p.B]:0.00} V   {-r.Currents.GetValueOrDefault(p.Name):0.000} A" : "Output not simulated";
        private void AdjustPsu(Func<Part,Part> update)
        {
            if(!IsPsu || Selected is not Part p) return;
            var q=update(p); if(q==p)return;
            Circuit.Parts[Circuit.Parts.IndexOf(p)]=q; Selected=q;
            if(Result!=null && !timer.IsEnabled) Advance(); else Refresh();
        }
        public bool Electron { get; set; }
        public string FrameRate { get; private set; } = "— FPS";
        public void SetFrameRate(double fps) { string value = fps > 0 ? $"{fps:0} FPS" : "— FPS"; if (FrameRate == value) return; FrameRate = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FrameRate))); }
        public string Status { get; private set; } = "Ready";
        public record ScopeSample(double Time, Dictionary<string,double> Values);
        public List<ScopeSample> Trace { get; } = new();
        public string[] Channels => new[]{"None"}.Concat(Circuit.Parts.Where(p=>p.Kind!="Ground").SelectMany(p=>new[]{p.Name+" V",p.Name+" I"})).ToArray();
        public string Channel1 {get;set;}="None";
        public string Channel2 {get;set;}="None";
        public string Channel3 {get;set;}="None";
        public string Channel4 {get;set;}="None";
        public string Results => Result == null ? "Simulation stopped" : string.Join("\n",Circuit.Parts.Where(p=>p.Kind!="Ground").Select(p=>$"{p.Name}: {Result.Voltages[p.A]-Result.Voltages[p.B]:0.000} V   {Result.Currents[p.Name]*1000:0.000} mA"));
        public Wire? SelectedWire { get; private set; }
        public Part? Selected { get; private set; }
        public string Reference => Selected?.Name ?? "—";
        public string Component => Selected?.Kind ?? "—";
        public bool CanEdit => Result == null && !timer.IsEnabled && audio == null;
        public bool CanEditValue => CanEdit && Selected is Part p && !IsMeter(p.Kind) && p.Kind != "Ground";
        private AudioSession? audio;
        private NAudio.Wave.WaveOut? preview;
        private NAudio.Wave.AudioFileReader? previewReader;
        public bool IsPot => Selected?.Kind=="Potentiometer" && Selected.C!=null;
        public double PotPosition { get=>100*(Selected?.Wiper??0.5); set { if(!IsPot || Selected is not Part p)return; var q=p with {Wiper=Math.Clamp(value/100,0,1)}; if(q==p)return; Circuit.Parts[Circuit.Parts.IndexOf(p)]=q; Selected=q; if(audio!=null)audio.Wipers[p.Name]=q.Wiper; else if(Result!=null)Advance(); Refresh(); } }
        public ICommand PreviewAudio { get; }
        public ICommand ToneAudio { get; }
        public ICommand StopPreview { get; }
        private void Preview(bool tone)
        {
            if(!CanEdit)return;
            timer.Stop(); CloseAudio(); Result=null;
            try
            {
                preview=new NAudio.Wave.WaveOut();
                if(tone)
                {
                    var pcm=new NAudio.Wave.BufferedWaveProvider(new NAudio.Wave.WaveFormat(44100,16,1));
                    var bytes=new byte[44100*2];
                    for(int i=0;i<44100;i++){short sample=(short)(Math.Sin(2*Math.PI*440*i/44100)*4000); bytes[2*i]=(byte)sample; bytes[2*i+1]=(byte)(sample>>8);}
                    pcm.AddSamples(bytes,0,bytes.Length); preview.Init(pcm);
                }
                else { if(Selected?.AudioPath is not string path)throw new InvalidOperationException("Select an audio file first."); previewReader=new NAudio.Wave.AudioFileReader(path); preview.Init(previewReader); }
                preview.Play(); Status=tone?"440 Hz test tone (one second); click Stop preview afterwards.":"Independent file preview playing";
            }
            catch(Exception e){CloseAudio(); Status="Preview failed: "+e.Message;}
            Refresh();
        }
        private bool audioEnabled;
        public bool AudioEnabled { get => audioEnabled; set { if(audioEnabled==value)return; audioEnabled=value; if(Result!=null || audio!=null) Simulate(); Refresh(); } }
        private double audioVolume=0.2;
        public double AudioVolume { get=>audioVolume; set { audioVolume=Math.Clamp(value,0,1); if(audio!=null) audio.Volume=(float)audioVolume; } }
        public bool IsAudioInput => Selected?.Kind=="Audio input";
        public string AudioPath => Selected?.AudioPath ?? "Generated waveform";
        public ICommand BrowseAudio { get; }
        public ICommand ClearAudio { get; }
        public ICommand TestAudio { get; }
        public string AudioStatus => audio?.Status ?? Status;
        private void ChooseAudio()
        {
            if (Selected is not Part p || !IsAudioInput) return;
            var dialog = new OpenFileDialog { Filter = "Audio files|*.wav;*.mp3", CheckFileExists = true };
            if (dialog.ShowDialog() != true) return;
            SetAudioFile(p, dialog.FileName);
        }
        private void SetAudioFile(Part p, string? path)
        {
            if(!CanEdit)return;
            timer.Stop();
            CloseAudio();
            Result = null;
            Edit(() => { var q = p with { AudioPath = path }; Circuit.Parts[Circuit.Parts.IndexOf(p)] = q; Selected = q; });
            audioEnabled = true;
            Simulate();
        }
        private void StartAudioTest()
        {
            if (Selected is not Part p || !IsAudioInput) return;
            audioEnabled = true;
            Simulate();
        }
        public void CloseAudio() { audio?.Dispose(); audio=null; preview?.Stop(); preview?.Dispose(); preview=null; previewReader?.Dispose(); previewReader=null; }
        public bool IsSignal => CanEdit && Selected?.Kind is "AC voltage" or "Audio input" or "Pulse";
        public double Frequency {get=>Selected?.Frequency??50;set=>UpdateSignal(p=>p with {Frequency=Math.Max(0.01,value)});}
        public double Offset {get=>Selected?.Offset??0;set=>UpdateSignal(p=>p with {Offset=value});}
        public string[] Waveforms {get;}=["Sine","Square","Triangle"];
        public string Waveform {get=>Selected?.Waveform??"Sine";set=>UpdateSignal(p=>p with {Waveform=value});}
        private void UpdateSignal(Func<Part,Part> f){if(IsSignal && Selected is Part p) { var q=f(p); if(q==p)return; Edit(()=>{Selected=q;Circuit.Parts[Circuit.Parts.IndexOf(p)]=q;}); }}
        public double Timebase {get;set;}=2;
        public string[] TriggerModes {get;}=["Free run","Rising","Falling"];
        public string TriggerMode {get;set;}="Free run";
        public double TriggerLevel {get;set;}
        public static bool ParseEngineering(string input,out double value)
        {
            value=0; var m=System.Text.RegularExpressions.Regex.Match(input.Trim(),@"^([+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?)\s*([pnumµμkKMGT]?)\s*(?:Ω|ohm|F|H|V|A|Hz)?$",System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if(!m.Success || !double.TryParse(m.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out value))return false;
            value*=m.Groups[2].Value switch {"p"=>1e-12,"n"=>1e-9,"u" or "µ" or "μ"=>1e-6,"m"=>1e-3,"k" or "K"=>1e3,"M"=>1e6,"G"=>1e9,"T"=>1e12,_=>1}; return double.IsFinite(value);
        }
        public string FrequencyText {get=>Frequency.ToString("G",System.Globalization.CultureInfo.InvariantCulture);set{if(ParseEngineering(value,out double f)&&f>0)Frequency=f;}}

        public double VoltageScale {get;set;}=0;
        public double CurrentScale {get;set;}=0;
        public void ToggleSwitch(Part p){if(p.Kind=="Switch"){var q=p with {Value=p.Value==0?1:0};Circuit.Parts[Circuit.Parts.IndexOf(p)]=q;Selected=q;if(!CanEdit)Simulate();else Refresh();}}
        public string Value { get => Selected?.Value.ToString("G",System.Globalization.CultureInfo.InvariantCulture) ?? ""; set { if(CanEditValue && Selected!=null && ParseEngineering(value,out double v) && double.IsFinite(v)) { var p=Selected; Edit(()=> { Selected=p with {Value=v}; Circuit.Parts[Circuit.Parts.IndexOf(p)]=Selected; }); } } }
        private readonly Stack<string> undo=new(),redo=new();
        private Solver solver = new();
        private readonly System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
        public string[] Samples { get; } = SampleCircuits.Discover(["Voltage divider","RC charging","RL charging","LED circuit","Diode rectifier","Zener regulator","NPN switch","Transistor LED cutoff","Transistor LED saturation","Two transistor astable","PNP switch","MOSFET switch","RC charge and discharge","Bridge rectifier","Transistor amplifier","Meter demonstration","RC low-pass","RC high-pass","Smoothed bridge","AC resistive load","AC capacitive load","AC inductive load","RLC series","RLC parallel","AC LED indicator","Diode clipper","Smoothed half-wave","AC lamp","Variable supply demo","Fuse overload","Potentiometer divider","Audio volume control","Speaker AC demo","Direct audio to speaker","BC547 audio amplifier"]);
        private string? sample;
        public string? Sample { get=>sample; set { if(!CanEdit||value==null||value==sample)return; sample=value; Stop.Execute(null); Edit(()=>{Circuit=SampleCircuits.Create(value);Selected=null; Channel1= Circuit.Parts.FirstOrDefault(p=>p.Kind=="Capacitor")?.Name+" V"; if(!Channels.Contains(Channel1)) Channel1=Channels.ElementAtOrDefault(1)??"None"; Channel2=Channels.ElementAtOrDefault(3)??"None"; Channel3=Channel4="None"; if(value=="BC547 audio amplifier"){Timebase=0.01;Channel1="AI1 V";Channel2="SP1 V";Channel3="SP1 I";}else if(Circuit.Parts.Any(p=>p.Kind=="AC voltage")){Timebase=0.1;Channel1="V1 V";var load=Circuit.Parts.LastOrDefault(p=>p.Kind!="Ground");Channel2=load?.Name+" V";Channel3=load?.Name+" I";}}); } }
        public ICommand Run {get;}
        public ICommand Stop {get;}
        public ICommand New {get;}
        public ICommand Open {get;}
        public ICommand Save {get;}
        public ICommand Undo {get;}
        public ICommand Redo {get;}
        public ICommand Delete {get;}
        public ICommand Rotate {get;}
        public ICommand RotateBack {get;}
        public ICommand FlipHorizontal {get;}
        public ICommand FlipVertical {get;}
        public ICommand WireMode {get;}
        public MainViewModel()
        {
            PreviewAudio=new Command(()=>Preview(false)); ToneAudio=new Command(()=>Preview(true)); StopPreview=new Command(()=>{CloseAudio(); Status="Audio stopped"; Refresh();}); BrowseAudio = new Command(ChooseAudio); ClearAudio = new Command(() => { if (Selected is Part p && IsAudioInput) SetAudioFile(p, null); }); TestAudio = new Command(StartAudioTest);
            timer.Tick+=(_,_)=>Advance(); Run=new Command(Simulate); Stop=new Command(()=>{timer.Stop();CloseAudio();Result=null; Status="Simulation stopped"; Refresh();}); New=new Command(()=>Edit(()=>{Circuit=new();Selected=null;}),()=>CanEdit); Open=new Command(Load,()=>CanEdit); Save=new Command(Store); Undo=new Command(()=>Restore(undo,redo),()=>CanEdit); Redo=new Command(()=>Restore(redo,undo),()=>CanEdit); Delete=new Command(()=>{if(Selected!=null) Edit(()=>{Circuit.Parts.Remove(Selected);Selected=null;}); else if(SelectedWire is Wire w) Edit(()=>{Circuit.Wires.Remove(w);SelectedWire=null;});},()=>CanEdit); Rotate=new Command(()=>TransformSelected(0),()=>CanEdit); RotateBack=new Command(()=>TransformSelected(1),()=>CanEdit); FlipHorizontal=new Command(()=>TransformSelected(2),()=>CanEdit); FlipVertical=new Command(()=>TransformSelected(3),()=>CanEdit); WireMode=new Command(()=>{Tool="Wire";Refresh();},()=>CanEdit);
            Circuit.Parts.AddRange([new("V1","DC voltage",new(100,100),new(100,200),12),new("R1","Resistor",new(200,60),new(300,60),1000),new("R2","Resistor",new(400,100),new(400,200),1000),new("G1","Ground",new(250,260),new(250,260),0)]);
            Circuit.Wires.AddRange([new(new(100,100),new(100,60)),new(new(100,60),new(200,60)),new(new(300,60),new(400,60)),new(new(400,60),new(400,100)),new(new(400,200),new(400,260)),new(new(400,260),new(250,260)),new(new(250,260),new(100,260)),new(new(100,260),new(100,200))]);
        }
        public void Refresh() { PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(null)); CommandManager.InvalidateRequerySuggested(); }
        public void Select(Part? p) { Selected=p; SelectedWire=null; Refresh(); }
        public void SelectWire(Wire? w) { Selected=null; SelectedWire=w; Refresh(); }
        private void TransformSelected(int mode)
        {
            if(Selected is not Part p) return;
            Edit(()=>
            {
                int cx=p.A.X, cy=p.A.Y;
                Node Transform(Node n)
                {
                    int x=n.X-cx, y=n.Y-cy;
                    if(mode>=2) return mode==2?new(cx-x,cy+y):new(cx+x,cy-y);
                    double k=Math.Sqrt(0.5), sign=mode==0?1:-1;
                    return new(cx+(int)Math.Round((x-sign*y)*k),cy+(int)Math.Round((sign*x+y)*k));
                }
                int angle=p.GroundAngle;
                angle=mode switch {0=>angle+45,1=>angle-45,2=>-angle,_=>180-angle};
                var q=p with {A=Transform(p.A),B=Transform(p.B),C=p.C is Node c?Transform(c):null,D=p.D is Node d?Transform(d):null,E=p.E is Node e?Transform(e):null,Mirrored=p.Mirrored^(mode>=2),GroundAngle=(angle%360+360)%360};
                ReplacePart(p,q);
            });
        }

        public void ReplacePart(Part p, Part q)
        {
            var pairs = new Dictionary<Node,Node> { [p.A]=q.A }; pairs[p.B]=q.B;
            if(p.C is Node c && q.C is Node d) pairs[c]=d;
            if(p.D is Node pd && q.D is Node qd) pairs[pd]=qd;
            if(p.E is Node pe && q.E is Node qe) pairs[pe]=qe;
            foreach(var pair in pairs)
            {
                if(pair.Key==pair.Value) continue;
                SplitAt(pair.Key);
                if(Circuit.Wires.Any(w=>w.A==pair.Key || w.B==pair.Key) || Circuit.Parts.Any(other=>other!=p && other.Terminals().Contains(pair.Key))) AddRoute(pair.Key,pair.Value);
            }
            Circuit.Parts[Circuit.Parts.IndexOf(p)]=q; Selected=q;
        }
        public static Node RouteCorner(Node a,Node b)
        {
            int dx=b.X-a.X, dy=b.Y-a.Y, diagonal=Math.Min(Math.Abs(dx),Math.Abs(dy));
            return new(a.X+Math.Sign(dx)*diagonal,a.Y+Math.Sign(dy)*diagonal);
        }
        public static Node ComponentEnd(Node a,Node b)
        {
            double dx=b.X-a.X, dy=b.Y-a.Y, angle=Math.Round(Math.Atan2(dy,dx)/(Math.PI/4))*Math.PI/4;
            double length=dx*Math.Cos(angle)+dy*Math.Sin(angle);
            return new(a.X+(int)Math.Round(length*Math.Cos(angle)),a.Y+(int)Math.Round(length*Math.Sin(angle)));
        }
        public void AddRoute(Node a,Node b)
        {
            var mid=RouteCorner(a,b);
            foreach(var w in new[]{new Wire(a,mid),new Wire(mid,b)}) if(w.A!=w.B && !Circuit.Wires.Contains(w) && !Circuit.Wires.Contains(new Wire(w.B,w.A))) Circuit.Wires.Add(w);
        }
        public void SplitAt(Node n)
        {
            foreach(var w in Circuit.Wires.ToArray())
            {
                if(n==w.A || n==w.B) continue;
                if((long)(n.X-w.A.X)*(w.B.Y-w.A.Y)==(long)(n.Y-w.A.Y)*(w.B.X-w.A.X) && n.X>=Math.Min(w.A.X,w.B.X) && n.X<=Math.Max(w.A.X,w.B.X) && n.Y>=Math.Min(w.A.Y,w.B.Y) && n.Y<=Math.Max(w.A.Y,w.B.Y)) { Circuit.Wires.Remove(w); Circuit.Wires.Add(new(w.A,n)); Circuit.Wires.Add(new(n,w.B)); }
            }
        }
        public void Edit(Action action) { if(!CanEdit)return; undo.Push(JsonSerializer.Serialize(Circuit)); redo.Clear(); bool live=Result!=null || audio!=null; Trace.Clear(); action(); if(live) Simulate(); else Refresh(); }
        public void Restore(Stack<string> from,Stack<string> to) { if(!CanEdit||from.Count==0)return; to.Push(JsonSerializer.Serialize(Circuit)); Circuit=JsonSerializer.Deserialize<Circuit>(from.Pop())!; Selected=null;SelectedWire=null;timer.Stop();CloseAudio();Result=null;Trace.Clear();Refresh(); }
        public void Simulate() { Tool="Select"; CloseAudio(); solver=new();
            if(AudioEnabled && !Circuit.Parts.Any(p=>p.Kind=="Speaker")) { Status="Add a speaker to hear the circuit."; timer.Stop(); Refresh(); return; }
            if(AudioEnabled && Circuit.Parts.Any(p=>p.Kind=="Speaker")) { Trace.Clear(); speakerCache.Clear(); Result=null; try { audio=new AudioSession(new Circuit {Parts=Circuit.Parts.ToList(),Wires=Circuit.Wires.ToList()}); audio.Volume=(float)AudioVolume; timer.Start(); } catch(Exception e) { Status="Audio startup failed: " + e.Message; timer.Stop(); } Refresh(); return; }
            if(Circuit.Parts.Any(p=>p.Kind=="Audio input" && !string.IsNullOrWhiteSpace(p.AudioPath))) { Status="Enable audible simulation to use an audio file."; Result=null; timer.Stop(); Refresh(); return; } Trace.Clear(); speakerCache.Clear(); if(!Channels.Contains(Channel1)||Channel1=="None") Channel1=Channels.ElementAtOrDefault(1)??"None"; Advance(); if(Result!=null && Circuit.Parts.Any(p=>p.Kind is "Capacitor" or "Inductor" or "AC voltage" or "Audio input" or "Pulse" or "Fuse" or "Variable supply"))timer.Start(); else timer.Stop(); Refresh(); }
        private void Advance()
        {
            if(audio!=null)
            {
                audio.PumpPlayback();
                while(audio.Frames.TryDequeue(out var frame))
                {
                    Result=frame.Result;
                    var values=new Dictionary<string,double>();
                    foreach(var p in Circuit.Parts.Where(p=>p.Kind!="Ground")) { values[p.Name+" V"]=Result.Voltages.GetValueOrDefault(p.A)-Result.Voltages.GetValueOrDefault(p.B); values[p.Name+" I"]=Result.Currents.GetValueOrDefault(p.Name); }
                    Trace.Add(new(frame.Time,values));
                }
                if(Trace.Count>20000)Trace.RemoveRange(0,Trace.Count-20000);
                speakerCache.Clear(); Status=audio.Status;
                foreach(string property in new[]{nameof(Result),nameof(Results),nameof(Status),nameof(SpeakerReading),nameof(AudioStatus)})PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(property));
                return;
            }
            try
            {
                double frequency=Circuit.Parts.Where(p=>p.Kind is "AC voltage" or "Audio input" or "Pulse").Select(p=>p.Frequency).DefaultIfEmpty(1).Max();
                double dt=1/Math.Max(1000,frequency*40);
                int steps=(int)Math.Clamp(Math.Ceiling(0.016/dt),1,2000);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var parts=Circuit.Parts.Where(p=>p.Kind!="Ground").Select(p=>(Part:p,V:p.Name+" V",I:p.Name+" I")).ToArray();
                for(int i=0;i<steps;i++)
                {
                    Result=solver.Step(Circuit,dt);
                    var values=new Dictionary<string,double>(parts.Length*2);
                    foreach(var entry in parts)
                    {
                        values[entry.V]=Result.Voltages[entry.Part.A]-Result.Voltages[entry.Part.B];
                        values[entry.I]=Result.Currents[entry.Part.Name];
                    }
                    Trace.Add(new(solver.Time,values));
                    if(clock.Elapsed.TotalMilliseconds>=5)break;
                }
                if(Trace.Count>20000)Trace.RemoveRange(0,Trace.Count-20000);
                speakerCache.Clear();
                Status=$"Simulation running — {solver.Time:0.00} s";
            }
            catch(Exception e)
            {
                timer.Stop();
                Result=null;
                speakerCache.Clear();
                Status=e.Message; Refresh();
            }
            foreach(string property in new[]{nameof(Result),nameof(Results),nameof(Status),nameof(PsuReading),nameof(SpeakerReading)})PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(property));
        }
        public void AddPart(Node a,Node b) { if(!CanEdit)return; if(Tool=="Op-amp") { int j=1; while(Circuit.Parts.Any(p=>p.Name=="U"+j))j++; var q=new Part("U"+j,"Op-amp",a,new Node(a.X,a.Y+40),100000,C: new Node(a.X+100,a.Y+20),D: new Node(a.X+40,a.Y-40),E: new Node(a.X+40,a.Y+80)); Edit(()=>{foreach(var n in q.Terminals())SplitAt(n);Circuit.Parts.Add(q);}); return; } string prefix=Tool switch {"Resistor"=>"R","Speaker"=>"SP","Lamp"=>"LP","Fuse"=>"F","Potentiometer"=>"RV","Variable supply"=>"V","DC voltage" or "AC voltage" or "Audio input" or "Pulse"=>"V","DC current"=>"I","Ground"=>"G","Switch"=>"S","Voltmeter" or "DC voltmeter" or "AC voltmeter"=>"VM","Capacitor"=>"C","Inductor"=>"L","Diode" or "LED" or "Zener"=>"D","NPN" or "PNP" or "MOSFET"=>"Q",_=>"AM"}; int i=1;while(Circuit.Parts.Any(p=>p.Name==prefix+i))i++; Node? gate=Tool is "Potentiometer" or "NPN" or "PNP" or "MOSFET"?new Node((a.X+b.X)/2-(int)Math.Round(40.0*(b.Y-a.Y)/Math.Max(1,Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2)))),(a.Y+b.Y)/2-(int)Math.Round(40.0*(b.Y==a.Y?b.X-a.X:-(b.X-a.X))/Math.Max(1,Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2))))):null; Edit(()=>{SplitAt(a);SplitAt(b); if(gate is Node g)SplitAt(g); Circuit.Parts.Add(new(prefix+i,Tool,a,b,Tool switch {"Audio input"=>0.02,"Resistor"=>1000,"Speaker"=>8,"Lamp"=>100,"Fuse"=>0.1,"Potentiometer"=>1000,"Variable supply"=>12,"DC voltage" or "AC voltage" or "Pulse"=>12,"DC current"=>0.01,"Capacitor"=>0.001,"Inductor"=>0.1,"Zener"=>5.1,"NPN" or "PNP" or "MOSFET"=>1,_=>0},gate,Tool=="Audio input"?1000:Tool=="Pulse"?1:50));}); }
        private void Load() { if(!CanEdit)return; var d=new OpenFileDialog{Filter="Circuit|*.circuit"}; if(d.ShowDialog()!=true)return; try { var c=JsonSerializer.Deserialize<Circuit>(File.ReadAllText(d.FileName))!; Edit(()=>{Circuit=c;Selected=null;}); } catch(Exception e){Status=e.Message;Refresh();} }
        private void Store() { var d=new SaveFileDialog{Filter="Circuit|*.circuit"}; if(d.ShowDialog()!=true)return; try {File.WriteAllText(d.FileName,JsonSerializer.Serialize(Circuit,new JsonSerializerOptions{WriteIndented=true}));Status="Saved";}catch(Exception e){Status=e.Message;}Refresh(); }
    }
}
