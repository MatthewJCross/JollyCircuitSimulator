namespace JollyCircuitSimulator.Models
{
    public record Node(int X, int Y);
    public record Part(string Name, string Kind, Node A, Node B, double Value, Node? C = null, double Frequency = 50, double Offset = 0, string Waveform = "Sine", double CurrentLimit = 3, double Sensitivity = 88, double RatedPower = 20, double Distance = 1, bool Mirrored = false, int GroundAngle = 0, string? AudioPath = null, double Wiper = 0.5, string LedColor = "Red", double InitialVoltage = 0, Node? D = null, Node? E = null)
    {
        public IEnumerable<Node> Terminals() => Kind == "Ground" ? new[]{A} : new[]{A,B,C,D,E}.OfType<Node>();
    }
    public record Wire(Node A, Node B);
    public class Circuit
    {
        public List<Part> Parts { get; set; } = new();
        public List<Wire> Wires { get; set; } = new();
    }
    public record Result(Dictionary<Node,double> Voltages, Dictionary<string,double> Currents, Dictionary<Wire,double> Flows);
    public sealed class Solver
    {
        private readonly Dictionary<string,double> history = new();
        private Dictionary<Node,double> guess = new();
        public Func<Part,double,double?>? AudioSample { get; init; }
        public Func<Part,double>? WiperPosition { get; init; }
        public double Time { get; private set; }
        // Smooth piecewise junction: bounded slope avoids exponential overflow.
        private static (double g,double offset) Junction(double v,double slope,double threshold=0.7,double width=0.005)
        {
            const double leakage=1e-9;
            double z=v-threshold;
            double h=Math.Sqrt(z*z+width*width);
            double positive=z>=0?z+h:width*width/(h-z);
            double current=leakage*v+slope*0.5*positive;
            double g=leakage+slope*0.5*positive/h;
            return (g,current-g*v);
        }
        public Result Step(Circuit c, double dt)
        {
            return Advance(c, dt, 0);
        }
        private Result Advance(Circuit c, double dt, int depth)
        {
            var savedGuess = guess;
            var savedHistory = new Dictionary<string,double>(history);
            double savedTime = Time;
            void Restore()
            {
                guess = savedGuess;
                history.Clear();
                foreach(var entry in savedHistory) history.Add(entry.Key, entry.Value);
                Time = savedTime;
            }
            try { return Solve(c, dt); }
            catch(ConvergenceException)
            {
                Restore();
                if(depth >= 8) throw;
                try
                {
                    Advance(c, dt / 2, depth + 1);
                    return Advance(c, dt / 2, depth + 1);
                }
                catch { Restore(); throw; }
            }
        }
        private sealed class ConvergenceException : InvalidOperationException
        {
            public ConvergenceException(double time=0,double dt=0) : base($"Nonlinear simulation did not converge at {time:G6} s (step {dt:G4} s).") { }
        }
        private Result Solve(Circuit c, double dt)
        {
            var nodes = c.Parts.SelectMany(p => p.Terminals()).Concat(c.Wires.SelectMany(w=>new[]{w.A,w.B})).Distinct().ToList();
            var ground = c.Parts.Where(p=>p.Kind=="Ground").Select(p=>p.A).ToHashSet();
            foreach(var p in c.Parts.Where(p=>p.Kind is "Voltmeter" or "DC voltmeter" or "AC voltmeter" or "Ammeter" or "DC ammeter" or "AC ammeter"))
            {
                var visited=new HashSet<Node>{p.A}; var queue=new Queue<Node>(); queue.Enqueue(p.A);
                while(queue.Count>0){var a=queue.Dequeue(); foreach(var w in c.Wires){var b=w.A==a?w.B:w.B==a?w.A:null; if(b!=null && visited.Add(b))queue.Enqueue(b);}}
                if(visited.Contains(p.B))throw new InvalidOperationException($"{p.Name} is bypassed by a wire. Remove the bypass or connect the meter across two different nodes.");
            }
            if(ground.Count==0) throw new InvalidOperationException("Add ground.");
            var u=nodes.Where(n=>!ground.Contains(n)).ToList();
            var sources=c.Parts.Where(p=>p.Kind is "DC voltage" or "AC voltage" or "Audio input" or "Pulse" or "Ammeter" or "DC ammeter" or "AC ammeter" or "Variable supply" or "Op-amp" or "Transformer" or "CV/CC regulator").ToList();
            int n=u.Count+sources.Count+c.Wires.Count;
            var indices=u.Select((node,index)=>(node,index)).ToDictionary(t=>t.node,t=>t.index);
            int Id(Node a)=>indices.GetValueOrDefault(a,-1);
            double V(Node a)=>guess.GetValueOrDefault(a);
            double Old(Part p)=>history.GetValueOrDefault(p.Name,p.Kind=="Capacitor"?p.InitialVoltage:0);
            double Supply(Part p)=>p.Kind == "Audio input" && AudioSample?.Invoke(p,Time+dt) is double sample ? p.Offset+p.Value*sample : p.Kind switch {"AC voltage" or "Audio input"=>p.Offset+p.Value*(p.Waveform switch {"Square"=>Math.Sign(Math.Sin(2*Math.PI*p.Frequency*(Time+dt))),"Triangle"=>2/Math.PI*Math.Asin(Math.Sin(2*Math.PI*p.Frequency*(Time+dt))),_=>Math.Sin(2*Math.PI*p.Frequency*(Time+dt))}),"Pulse"=>p.Offset+((Time+dt)*p.Frequency%1<0.5?p.Value:0),"Ammeter" or "DC ammeter" or "AC ammeter"=>0,_=>p.Value};
            (double g,double offset) Diode(double v,double threshold) { return Junction(v,0.1,threshold,0.001); }
            (double g,double offset) Zener(double v,double threshold)
            {
                var f=Diode(v,0.7);
                var r=Diode(-v,threshold);
                return (f.g+r.g,f.offset-r.offset);
            }
            (double g,double offset) Model(Part p)=>p.Kind switch {"Resistor" or "Lamp" or "Potentiometer" or "Speaker"=>(1/Math.Max(p.Value,1e-6),0),"Fuse"=>(Old(p)>0?1e-12:100,0),"Switch"=>(p.Value==0?1e-12:1000,0),"Capacitor"=>(p.Value/dt,-p.Value/dt*Old(p)),"Inductor"=>(dt/p.Value,Old(p)),"Diode"=>p.Value>1?Junction(V(p.A)-V(p.B),p.Value,0.7,0.001):Diode(V(p.A)-V(p.B),0.7),"LED"=>Diode(V(p.A)-V(p.B),2),"Zener"=>Zener(V(p.A)-V(p.B),p.Value),"Voltmeter" or "DC voltmeter" or "AC voltmeter"=>(1e-9,0),"DC current"=>(0,p.Value),_=>(1e-12,0)};
            bool Trans(Part p)=>p.Kind is "NPN" or "PNP" or "MOSFET";
            var limited = new HashSet<string>();
            var opModes = new Dictionary<string,int>();
            bool passiveNewton = !c.Parts.Any(p=>Trans(p) || p.Kind is "Variable supply" or "Potentiometer" or "CV/CC regulator");
            double[] x=new double[n]; bool converged=false;
            for(int iteration=0;iteration<320;iteration++)
            {
                var m=new double[n,n+1];
                void Add(int i,int j,double v){if(i>=0&&j>=0)m[i,j]+=v;}
                void Conduct(Node a,Node b,double g,double offset){int i=Id(a),j=Id(b);Add(i,i,g);Add(j,j,g);Add(i,j,-g);Add(j,i,-g);Add(i,n,-offset);Add(j,n,offset);}
                void Source(Node a,Node b,int k,double v){int i=Id(a),j=Id(b);Add(i,k,1);Add(j,k,-1);Add(k,i,1);Add(k,j,-1);m[k,n]=v;}
                foreach(var p in c.Parts)
                {
                    if(p.Kind=="Ground"||sources.Contains(p))continue;
                    if(p.Kind=="Potentiometer" && p.C is Node wiper) { double f=Math.Clamp(WiperPosition?.Invoke(p)??p.Wiper,0,1); Conduct(p.A,wiper,1/Math.Max(0.001,p.Value*f),0); Conduct(wiper,p.B,1/Math.Max(0.001,p.Value*(1-f)),0); }
                    else if(Trans(p)&&p.C is Node gate)
                    {
                        if(p.Kind=="MOSFET")
                        {
                            double g=V(gate)-V(p.B)>2?Math.Clamp(p.Value,1e-6,10):1e-9;
                            Conduct(p.A,p.B,g,0);
                        }
                        else
                        {
                            double sign=p.Kind=="PNP"?-1:1;
                            double beta=Math.Clamp(p.Value,1,1000);
                            double af=beta/(beta+1), ar=0.5;
                            var f=Junction(sign*(V(gate)-V(p.B)),0.1);
                            var r=Junction(sign*(V(gate)-V(p.A)),0.1*af/ar);
                            Conduct(gate,p.B,f.g,sign*f.offset);
                            Conduct(gate,p.A,r.g,sign*r.offset);
                            void Transfer(Node a,Node b,Node controlA,Node controlB,double gain,double offset)
                            {
                                int i=Id(a),j=Id(b),k=Id(controlA),l=Id(controlB);
                                Add(i,k,gain); Add(i,l,-gain); Add(j,k,-gain); Add(j,l,gain);
                                Add(i,n,-offset); Add(j,n,offset);
                            }
                            Transfer(p.A,gate,gate,p.B,af*f.g,sign*af*f.offset);
                            Transfer(p.B,gate,gate,p.A,ar*r.g,sign*ar*r.offset);
                        }
                    }
                    else {var q=Model(p);if(!double.IsFinite(q.g)||q.g<0)throw new InvalidOperationException("Invalid component value.");Conduct(p.A,p.B,q.g,q.offset);}
                }
                for(int i=0;i<u.Count;i++)m[i,i]+=1e-12;
                for(int i=0;i<sources.Count;i++)
                {
                    var p=sources[i]; int k=u.Count+i;
                    if(p.Kind=="Variable supply" && limited.Contains(p.Name)) { Add(Id(p.A),k,1); Add(Id(p.B),k,-1); Add(k,k,1); m[k,n]=-Math.Max(0,p.CurrentLimit); }
                    else if(p.Kind=="Transformer" && p.C is Node secondaryA && p.D is Node secondaryB)
                    {
                        double ratio=p.Value;
                        Add(Id(secondaryA),k,1); Add(Id(secondaryB),k,-1); Add(Id(p.A),k,-ratio); Add(Id(p.B),k,ratio);
                        Add(k,Id(secondaryA),1); Add(k,Id(secondaryB),-1); Add(k,Id(p.A),-ratio); Add(k,Id(p.B),ratio);
                    }
                    else if(p.Kind=="CV/CC regulator" && p.C is Node input && p.D is Node voltageControl && p.E is Node currentControl)
                    {
                        double target=Math.Clamp(V(voltageControl)-V(p.B),0,5)*12;
                        double available=Math.Max(0,V(input)-V(p.B)-2);
                        double limit=Math.Clamp(V(currentControl)-V(p.B),0,5)*6;
                        if(limited.Contains(p.Name)) { Add(Id(p.A),k,1); Add(Id(p.B),k,-1); Add(k,k,1); m[k,n]=-limit; }
                        else Source(p.A,p.B,k,Math.Min(target,available));
                    }
                    else if(p.Kind=="Op-amp")
                    {
                        if(p.C is not Node output || p.D is not Node high || p.E is not Node low) throw new InvalidOperationException("Op-amp requires five terminals.");
                        int mode=opModes.GetValueOrDefault(p.Name);
                        Add(Id(output),k,1); Add(Id(low),k,-1); Add(k,Id(output),1);
                        if(mode!=0) Add(k,Id(mode>0?high:low),-1);
                        else { double gain=Math.Clamp(p.Value,1,1e6); Add(k,Id(low),-1); Add(k,Id(p.A),-gain); Add(k,Id(p.B),gain); }
                    }
                    else Source(p.A,p.B,k,Supply(p));
                }
                for(int i=0;i<c.Wires.Count;i++)Source(c.Wires[i].A,c.Wires[i].B,u.Count+sources.Count+i,0);
                for(int k=0;k<n;k++)
                {
                    int pivot=k;for(int i=k+1;i<n;i++)if(Math.Abs(m[i,k])>Math.Abs(m[pivot,k]))pivot=i;
                    if(Math.Abs(m[pivot,k])<1e-15)throw new InvalidOperationException("Singular circuit: check ideal wire loops.");
                    for(int j=k;j<=n;j++)(m[k,j],m[pivot,j])=(m[pivot,j],m[k,j]);
                    double d=m[k,k];for(int j=k;j<=n;j++)m[k,j]/=d;
                    for(int i=0;i<n;i++)if(i!=k){double a=m[i,k];if(a==0)continue;for(int j=k;j<=n;j++)m[i,j]-=a*m[k,j];}
                }
                for(int i=0;i<n;i++)x[i]=m[i,n];
                double error=u.Select((a,i)=>Math.Abs(x[i]-V(a))).DefaultIfEmpty().Max();
                if(!double.IsFinite(error) || x.Any(v=>!double.IsFinite(v))) throw new ConvergenceException();
                double damping = Math.Min(1, (c.Parts.Any(p=>p.Kind=="CV/CC regulator")?5:0.35) / Math.Max(error, 1e-12));
                if(passiveNewton)
                {
                    // The first full step establishes the ideal voltage-source and wire constraints.
                    // Subsequent steps minimise the convex passive circuit energy along the Newton direction.
                    damping=1;
                    if(iteration>0 && error>1e-7)
                    {
                        double Delta(Node a)=>Id(a)<0?0:x[Id(a)]-V(a);
                        double Derivative(double alpha)
                        {
                            double sum=0;
                            foreach(var p in c.Parts)
                            {
                                if(p.Kind=="Ground" || sources.Contains(p))continue;
                                double dv=Delta(p.A)-Delta(p.B), v=V(p.A)-V(p.B)+alpha*dv;
                                var q=p.Kind switch {"Diode"=>p.Value>1?Junction(v,p.Value,0.7,0.001):Diode(v,0.7),"LED"=>Diode(v,2),"Zener"=>Zener(v,p.Value),_=>Model(p)};
                                sum+=dv*(q.g*v+q.offset);
                            }
                            foreach(var a in u)sum+=1e-12*Delta(a)*(V(a)+alpha*Delta(a));
                            return sum;
                        }
                        if(Derivative(1)>0 && Derivative(0)<0)
                        {
                            double lo=0,hi=1;
                            for(int j=0;j<32;j++){double mid=(lo+hi)*0.5;if(Derivative(mid)>0)hi=mid;else lo=mid;}
                            damping=(lo+hi)*0.5;
                        }
                    }
                }
                if(error < 1e-7) damping = 1;
                guess=nodes.ToDictionary(a=>a,a=>Id(a)<0?0:V(a)+damping*(x[Id(a)]-V(a)));
                bool changed=false;
                foreach(var p in sources.Where(p=>p.Kind=="Variable supply"))
                {
                    double current=x[u.Count+sources.IndexOf(p)], voltage=V(p.A)-V(p.B);
                    if(!limited.Contains(p.Name) && current < -Math.Max(0,p.CurrentLimit)-1e-9) { limited.Add(p.Name); changed=true; }
                    else if(limited.Contains(p.Name) && voltage>p.Value+1e-7) { limited.Remove(p.Name); changed=true; }
                }
                foreach(var p in sources.Where(p=>p.Kind=="CV/CC regulator"))
                {
                    double current=x[u.Count+sources.IndexOf(p)], voltage=V(p.A)-V(p.B);
                    double target=Math.Min(Math.Clamp(V(p.D!)-V(p.B),0,5)*12,Math.Max(0,V(p.C!)-V(p.B)-2));
                    double limit=Math.Clamp(V(p.E!)-V(p.B),0,5)*6;
                    if(!limited.Contains(p.Name) && current < -limit-1e-7){limited.Add(p.Name);changed=true;}
                    else if(limited.Contains(p.Name) && voltage>target+1e-7){limited.Remove(p.Name);changed=true;}
                }
                foreach(var p in sources.Where(p=>p.Kind=="Op-amp"))
                {
                    double X(Node node)=>Id(node)<0?0:x[Id(node)];
                    double low=X(p.E!), high=X(p.D!), requested=low+Math.Clamp(p.Value,1,1e6)*(X(p.A)-X(p.B));
                    if(high<low-1e-7) throw new InvalidOperationException("Op-amp supply polarity reversed.");
                    int mode=requested>high+1e-7?1:requested<low-1e-7?-1:0;
                    if(mode!=opModes.GetValueOrDefault(p.Name)){opModes[p.Name]=mode;changed=true;}
                }
                if(!changed && error<1e-7){converged=true;break;}
            }
            if(!converged)throw new ConvergenceException(Time,dt);
            var currents=new Dictionary<string,double>();
            foreach(var p in c.Parts)
            {
                double v=V(p.A)-V(p.B),i=0;
                if(sources.Contains(p))i=x[u.Count+sources.IndexOf(p)];
                else if((p.Kind is "NPN" or "PNP") && p.C is Node baseNode)
                {
                    double sign=p.Kind=="PNP"?-1:1;
                    double beta=Math.Clamp(p.Value,1,1000), af=beta/(beta+1), ar=0.5;
                    double vf=sign*(V(baseNode)-V(p.B)), vr=sign*(V(baseNode)-V(p.A));
                    var f=Junction(vf,0.1); var r=Junction(vr,0.1*af/ar);
                    i=sign*(af*(f.g*vf+f.offset)-(r.g*vr+r.offset));
                }
                else if(p.Kind=="MOSFET" && p.C is Node gate)i=v*(V(gate)-V(p.B)>2?Math.Clamp(p.Value,1e-6,10):1e-9);
                else if(p.Kind=="Potentiometer" && p.C is Node wiper) i=(V(p.A)-V(wiper))/Math.Max(0.001,p.Value*Math.Clamp(WiperPosition?.Invoke(p)??p.Wiper,0,1));
                else if(p.Kind!="Ground"){var q=Model(p);i=q.g*v+q.offset;}
                currents[p.Name]=i;
                if(p.Kind=="Capacitor")history[p.Name]=v;
                if(p.Kind=="Inductor")history[p.Name]=i;
                if(p.Kind=="Fuse" && Math.Abs(i)>p.Value)history[p.Name]=1;
            }
            Time+=dt;
            return new Result(guess,currents,c.Wires.Select((w,i)=>(w,i)).ToDictionary(t=>t.w,t=>x[u.Count+sources.Count+t.i]));
        }
    }
}
