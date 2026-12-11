using JollyCircuitSimulator.Models;
foreach (string name in new[] { "Transistor LED cutoff", "Transistor LED saturation" })
{
    Circuit circuit = SampleCircuits.Create(name);
    Result result = new Solver().Step(circuit, 0.001);
    Part q = circuit.Parts.Single(p => p.Name == "Q1");
    double vce = result.Voltages[q.A] - result.Voltages[q.B];
    double current = result.Currents["LED1"];
    bool pass = name.EndsWith("cutoff") ? Math.Abs(current) < 1e-5 && vce > 1 : current > 0.005 && vce >= -0.01 && vce < 0.3;
    Console.WriteLine($"{name}: Vce={vce:F4} V, LED={current*1000:F4} mA, {(pass ? "PASS" : "FAIL")}");
    if (!pass) Environment.ExitCode = 1;
}

Circuit oscillator = SampleCircuits.Create("Two transistor astable");
Solver solver = new();
int transitions = 0;
bool? previous = null;
for (int step = 0; step < 15000; step++)
{
    Result result = solver.Step(oscillator, 0.001);
    bool on = result.Currents["LED1"] > 0.001;
    if (previous.HasValue && previous.Value != on) transitions++;
    previous = on;
}
Console.WriteLine($"Astable: {transitions} transitions in {solver.Time:F2} s");
if (transitions < 3) Environment.ExitCode = 1;

// Exercise capacitor charging and diode turn-off over multiple mains cycles.
foreach (double capacitance in new[] { 0.0047, 0.1 })
{
    Node ac1 = new(1, 0), ac2 = new(2, 0), positive = new(3, 0), negative = new(4, 0);
    Circuit bridge = new();
    bridge.Parts.AddRange(new Part[] { new("V1", "AC voltage", ac1, ac2, 30 * Math.Sqrt(2)), new("D1", "Diode", ac1, positive, 50), new("D2", "Diode", ac2, positive, 50), new("D3", "Diode", negative, ac1, 50), new("D4", "Diode", negative, ac2, 50), new("C1", "Capacitor", positive, negative, capacitance), new("R1", "Resistor", positive, negative, capacitance > 0.01 ? 2 : 100), new("G1", "Ground", negative, negative, 0) });
    Solver rectifier = new();
    double min = double.PositiveInfinity, max = 0;
    for (int step = 0; step < 1000; step++)
    {
        Result result = rectifier.Step(bridge, 0.0005);
        if (step >= 980) { double v = result.Voltages[positive]; min = Math.Min(min, v); max = Math.Max(max, v); }
    }
    bool pass = min > 25 && max < 43 && max - min < 5;
    Console.WriteLine($"Bridge {capacitance} F: {min:F3}–{max:F3} V, {(pass ? "PASS" : "FAIL")}");
    if (!pass) Environment.ExitCode = 1;
}

// Ideal output stage: CV and CC operation at the new control limits.
foreach (var test in new[] { (Load: 2.0, Voltage: 60.0, Current: 30.0), (Load: 1.0, Voltage: 30.0, Current: 30.0), (Load: 10.0, Voltage: 60.0, Current: 6.0) })
{
    Node positive = new(1, 0), negative = new(2, 0);
    Circuit supply = new();
    supply.Parts.AddRange(new Part[] { new("PSU1", "Variable supply", positive, negative, 60, CurrentLimit: 30), new("R1", "Resistor", positive, negative, test.Load), new("G1", "Ground", negative, negative, 0) });
    Result result = new Solver().Step(supply, 0.0005);
    bool pass = Math.Abs(result.Voltages[positive] - test.Voltage) < 0.001 && Math.Abs(result.Currents["R1"] - test.Current) < 0.001;
    Console.WriteLine($"PSU {test.Load} ohm: {(pass ? "PASS" : "FAIL")}");
    if (!pass) Environment.ExitCode = 1;
}
