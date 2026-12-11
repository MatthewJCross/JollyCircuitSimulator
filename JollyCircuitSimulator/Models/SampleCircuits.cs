using System.IO;
using System.Text.Json;

namespace JollyCircuitSimulator.Models
{
    public static class SampleCircuits
    {
        private static string SampleFolder => Path.Combine(AppContext.BaseDirectory, "Samples");
        private static IEnumerable<string> SampleFiles() => Directory.Exists(SampleFolder) ? Directory.EnumerateFiles(SampleFolder, "*.circuit", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>();
        public static string[] Discover(IEnumerable<string> builtIn) => builtIn.Concat(SampleFiles().Select(Path.GetFileNameWithoutExtension).OfType<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        public static Circuit Create(string name)
        {
            var path = SampleFiles().FirstOrDefault(file => string.Equals(Path.GetFileNameWithoutExtension(file), name, StringComparison.OrdinalIgnoreCase));
            if (path != null) return JsonSerializer.Deserialize<Circuit>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid sample circuit: " + path);
            var c=new Circuit();
            Node N(int x,int y)=>new(x,y);
            void P(string id,string kind,int ax,int ay,int bx,int by,double value,Node? gate=null)=>c.Parts.Add(new(id,kind,N(ax,ay),N(bx,by),value,gate,kind=="Pulse"?1:50));
            void W(int ax,int ay,int bx,int by)=>c.Wires.Add(new(N(ax,ay),N(bx,by)));
            if(name=="Two transistor astable")
            {
                P("V1","DC voltage",60,80,60,440,5);
                P("G1","Ground",60,440,60,440,0);
                P("R1","Resistor",200,80,200,140,1000);
                P("R2","Resistor",500,80,500,140,1000);
                P("R3","Resistor",300,80,300,140,47000);
                P("R4","Resistor",400,80,400,140,48000);
                P("LED1","LED",200,160,200,220,2);
                P("LED2","LED",500,160,500,220,2);
                c.Parts[^1]=c.Parts[^1] with {LedColor="Green"};
                P("Q1","NPN",200,320,200,400,100,N(160,360));
                P("Q2","NPN",500,320,500,400,100,N(460,360));
                P("C1","Capacitor",240,260,320,260,47e-6);
                c.Parts[^1]=c.Parts[^1] with {InitialVoltage=1};
                P("C2","Capacitor",460,300,380,300,47e-6);
                W(60,80,200,80); W(200,80,300,80); W(300,80,400,80); W(400,80,500,80);
                W(200,140,200,160); W(500,140,500,160);
                W(200,220,200,260); W(200,260,200,320); W(200,260,240,260);
                W(500,220,500,300); W(500,300,500,320); W(500,300,460,300);
                W(320,260,400,260); W(400,140,400,260); W(400,260,400,360); W(400,360,460,360);
                W(380,300,300,300); W(300,140,300,300); W(300,300,300,360); W(300,360,160,360);
                W(200,400,200,440); W(500,400,500,440); W(60,440,200,440); W(200,440,500,440);
                return c;
            }
            if(name is "Transistor LED cutoff" or "Transistor LED saturation")
            {
                P("V1","DC voltage",80,80,80,360,9);
                P("R1","Resistor",400,80,400,140,1000);
                P("LED1","LED",400,160,400,220,2);
                P("Q1","NPN",400,240,400,320,100,N(360,280));
                P("V2","DC voltage",180,280,180,360,name=="Transistor LED cutoff"?0:5);
                P("R2","Resistor",220,280,320,280,10000);
                P("G1","Ground",80,360,80,360,0);
                W(80,80,400,80); W(400,140,400,160); W(400,220,400,240);
                W(400,320,400,360); W(400,360,180,360); W(180,360,80,360);
                W(180,280,220,280); W(320,280,360,280);
                return c;
            }
            if(name=="BC547 audio amplifier")
            {
                P("V1","DC voltage",100,180,100,240,5);
                P("R3","Resistor",340,100,340,200,2200);
                P("R4","Resistor",340,320,340,420,1000);
                P("R1","Resistor",500,100,500,200,100);
                P("R2","Resistor",500,320,500,420,10);
                P("Q1","NPN",500,240,500,320,100,N(460,280));
                P("C1","Capacitor",560,220,640,220,1e-05);
                P("C2","Capacitor",240,280,300,280,1e-05);
                P("AI1","Audio input",180,280,180,360,0.02);
                c.Parts[^1]=c.Parts[^1] with {Frequency=1000};
                P("SP1","Speaker",700,260,700,340,8);
                P("G1","Ground",340,420,340,420,0);
                W(100,100,340,100);
                W(340,100,500,100);
                W(340,200,340,280);
                W(340,280,340,320);
                W(500,200,500,220);
                W(500,220,500,240);
                W(500,220,560,220);
                W(640,220,700,220);
                W(700,220,700,260);
                W(180,280,240,280);
                W(300,280,340,280);
                W(340,280,460,280);
                W(180,360,180,420);
                W(180,420,340,420);
                W(340,420,500,420);
                W(500,420,700,420);
                W(700,420,700,340);
                W(100,100,100,180);
                W(100,240,100,420);
                W(100,420,180,420);
                return c;
            }
            if(name is "Speaker AC demo" or "Direct audio to speaker")
            {
                P("V1",name=="Direct audio to speaker"?"Audio input":"AC voltage",100,80,100,300,4);
                c.Parts[0]=c.Parts[0] with {Frequency=100};
                P("G1","Ground",100,300,100,300,0);
                P("SP1","Speaker",400,80,400,300,8);
                W(100,80,400,80);
                W(400,300,100,300);
                return c;
            }
            if(name is "Potentiometer divider" or "Audio volume control")
            {
                bool audio=name=="Audio volume control";
                P("V1",audio?"Audio input":"DC voltage",100,100,100,300,audio?2:10);
                P("RV1","Potentiometer",300,100,300,300,audio?100:10000,N(260,200));
                P("G1","Ground",100,300,100,300,0);
                W(100,100,300,100); W(100,300,300,300);
                P(audio?"SP1":"VM1",audio?"Speaker":"Voltmeter",420,200,420,300,audio?8:0);
                W(260,200,260,340); W(260,340,460,340); W(460,340,460,200); W(460,200,420,200); W(420,300,300,300);
                return c;
            }
            if(name is "AC lamp" or "Variable supply demo" or "Fuse overload" or "Potentiometer divider")
            {
                P("V1",name=="AC lamp"?"AC voltage":"Variable supply",100,80,100,300,12);
                P("G1","Ground",100,300,100,300,0);
                W(100,80,200,80);
                P(name=="Fuse overload"?"F1":"R1",name=="Fuse overload"?"Fuse":"Resistor",200,80,300,80,name=="Fuse overload"?0.05:100);
                W(300,80,400,80);
                P(name=="Potentiometer divider"?"RV1":"LP1",name=="Potentiometer divider"?"Potentiometer":"Lamp",400,80,400,300,name=="Potentiometer divider"?100:100);
                W(400,300,100,300);
                return c;
            }
            if(name is "Bridge rectifier" or "Smoothed bridge") {
                P("V1","AC voltage",80,100,80,300,12); W(80,100,180,100); W(80,300,180,300);
                P("D1","Diode",180,100,300,100,1); P("D2","Diode",180,300,300,300,1); W(300,100,300,200); W(300,200,300,300);
                P("D3","Diode",180,200,180,100,1); P("D4","Diode",180,200,180,300,1); P("G1","Ground",180,200,180,200,0);
                W(300,200,400,200); P("R1","Resistor",400,200,400,400,1000); W(400,400,140,400); W(140,400,140,200); W(140,200,180,200); if(name=="Smoothed bridge"){W(400,200,480,200);P("C1","Capacitor",480,200,480,400,0.001);W(480,400,400,400);} return c;
            }
            if(name=="Transistor amplifier") {
                P("V1","DC voltage",80,80,80,320,12); P("R1","Resistor",240,80,240,160,1000); W(80,80,240,80); P("Q1","NPN",240,160,240,280,50,N(200,220)); W(240,280,240,320); W(240,320,80,320); P("G1","Ground",80,320,80,320,0);
                P("V2","DC voltage",80,220,80,280,0.8); W(80,280,80,320); P("R2","Resistor",80,220,200,220,1000); return c;
            }
            if(name=="Meter demonstration" || name.StartsWith("RC low") || name.StartsWith("RC high")) {
                bool meter=name=="Meter demonstration", high=name=="RC high-pass";
                P("V1",meter?"DC voltage":"AC voltage",100,100,100,300,12); W(100,100,200,100);
                P(high?"C1":"R1",high?"Capacitor":"Resistor",200,100,300,100,high?0.00001:1000); W(300,100,400,100);
                P(meter||high?"R2":"C1",meter||high?"Resistor":"Capacitor",400,100,400,300,meter||high?1000:0.00001);
                P("G1","Ground",100,300,100,300,0);
                if(meter){W(400,300,300,300);P("AM1","Ammeter",300,300,200,300,0);W(200,300,100,300);W(400,100,500,100);P("VM1","Voltmeter",500,100,500,300,0);W(500,300,400,300);}else W(400,300,100,300);
                return c;
            }
            if(name is "AC resistive load" or "AC capacitive load" or "AC inductive load" or "RLC series" or "RLC parallel" or "AC LED indicator" or "Diode clipper" or "Smoothed half-wave")
            {
                P("V1","AC voltage",80,80,80,300,5); P("G1","Ground",80,300,80,300,0);
                W(80,80,180,80);
                P("R1","Resistor",180,80,280,80,100); W(280,80,380,80);
                if(name=="RLC series") { P("L1","Inductor",380,80,380,160,0.1); P("C1","Capacitor",380,160,380,300,0.0001); }
                else if(name=="Smoothed half-wave") { P("D1","Diode",380,80,380,180,1); P("R2","Resistor",380,180,380,300,1000); W(380,180,480,180); P("C1","Capacitor",480,180,480,300,0.001); W(480,300,380,300); }
                else if(name=="RLC parallel") { P("L1","Inductor",380,80,380,300,0.1); W(380,80,480,80); P("C1","Capacitor",480,80,480,300,0.0001); W(480,300,380,300); }
                else if(name is "AC LED indicator" or "Diode clipper") { string k=name=="AC LED indicator"?"LED":"Diode"; P("D1",k,380,80,380,300,1); W(380,80,480,80); P("D2",k,480,300,480,80,1); W(480,300,380,300); }
                else { string k=name=="AC capacitive load"?"Capacitor":name=="AC inductive load"?"Inductor":"Resistor"; P(k=="Capacitor"?"C1":k=="Inductor"?"L1":"R2",k,380,80,380,300,k=="Capacitor"?0.0001:k=="Inductor"?0.1:100); }
                W(380,300,80,300); return c;
            }
            bool transistor=name.Contains("switch");
            P("V1",name=="Diode rectifier"?"AC voltage":name=="RC charge and discharge"?"Pulse":"DC voltage",100,100,100,200,12);
            P("R1","Resistor",200,60,300,60,name=="RL charging"?10:1000);
            P("G1","Ground",250,260,250,260,0);
            W(100,100,100,60);W(100,60,200,60);W(300,60,400,60);W(400,60,400,100);W(400,200,400,260);W(400,260,250,260);W(250,260,100,260);W(100,260,100,200);
            string kind=name switch {"RC charging" or "RC charge and discharge"=>"Capacitor","RL charging"=>"Inductor","LED circuit"=>"LED","Diode rectifier"=>"Diode","Zener regulator"=>"Zener","NPN switch"=>"NPN","PNP switch"=>"PNP","MOSFET switch"=>"MOSFET",_=>"Resistor"};
            double value=kind switch {"Capacitor"=>0.001,"Inductor"=>1,"Zener"=>5.1,"Resistor"=>1000,_=>1};
            if(transistor)
            {
                bool pnp=kind=="PNP";
                P("Q1",kind,400,pnp?200:100,400,pnp?100:200,value,N(360,150));
                P("V2","DC voltage",220,180,220,220,pnp?0:5);
                P("R2","Resistor",260,150,320,150,1000);
                W(220,180,220,150);W(220,150,260,150);W(320,150,360,150);W(220,220,220,260);W(220,260,250,260);
            }
            else P(kind switch {"Capacitor"=>"C1","Inductor"=>"L1","Resistor"=>"R2",_=>"D1"},kind,400,kind=="Zener"?200:100,400,kind=="Zener"?100:200,value);
            return c;
        }
    }
}
