# JollyCircuitSimulator

JollyCircuitSimulator is a Windows desktop application for designing, editing and simulating electronic circuits. It combines an interactive schematic editor, a custom circuit solver, live electrical measurements, animated current flow and audio simulation in a dark-themed interface.

The project is written in C# using .NET 10, WPF and MVVM, targeting x64 Windows. Rendering uses native WPF without requiring an external graphics engine.

## Features

- Interactive schematic editor with grid snapping, component selection, movement, rotation and mirroring.
- Horizontal, vertical and 45-degree wiring, including diamond bridge rectifier layouts.
- Zoom, pan, horizontal and vertical scrollbars, Fit Circuit and Reset Zoom.
- Undo, redo, component and wire deletion, and editable component properties.
- DC, AC and transient circuit simulation with animated current flow.
- Separate AC and DC voltmeters and ammeters with live readings and automatic unit scaling.
- Oscilloscope for observing circuit waveforms.
- Adjustable potentiometers, switches and variable power supplies during simulation.
- Editing lockout while simulation is running.
- Audio input, speaker simulation and audio playback using NAudio.
- JSON-based `.circuit` files and an extensible sample library.

## Supported components

| Category | Components |
| --- | --- |
| Sources | DC voltage, DC current, AC voltage, pulse, audio input, variable DC supply |
| Passive | Resistor, capacitor, inductor, potentiometer |
| Semiconductors | Diode, LED, Zener diode, NPN, PNP, MOSFET |
| Amplifiers | Five-terminal operational amplifier |
| Measurement | AC/DC voltmeters and ammeters, oscilloscope |
| Other | Switch, ground, fuse, lamp, speaker |
| Experimental models | Ideal transformer and controlled CV/CC regulator, supplied in the bench PSU sample |

## Simulation engine

The custom solver uses modified nodal analysis, transient energy-storage models and iterative nonlinear solving. Adaptive timestep subdivision and damping help handle semiconductor switching and capacitor charging. Component models are simplified for interactive simulation rather than manufacturer-specific SPICE accuracy.

DC meters display signed averaged measurements. AC meters measure RMS AC content over a rolling measurement window. The ideal variable supply supports voltage settings up to 60 V and current limits up to 30 A.

## Getting started

### Requirements

- Windows x64
- .NET 10 SDK
- Visual Studio with .NET desktop development and .NET 10 support
- NAudio 3.3.0 (restored automatically through NuGet)

Open `JollyCircuitSimulator.slnx` in Visual Studio, select the application project as the startup project, restore packages and build in Release configuration.

Alternatively, from the repository root on Windows:

```powershell
dotnet restore JollyCircuitSimulator.slnx
dotnet build JollyCircuitSimulator.slnx -c Release
dotnet run --project JollyCircuitSimulator/JollyCircuitSimulator.csproj -c Release
```

### Using the simulator

1. Choose a sample circuit or create a new circuit.
2. Select components from the toolbox and place them on the schematic.
3. Connect terminals using the Wire tool and provide a ground reference.
4. Select components to configure their electrical properties in SI units.
5. Click **Run** to start simulation and observe measurements, current flow and waveforms.
6. Adjust supported interactive controls while the simulation runs.
7. Click **Stop** before changing circuit topology.
8. Save the circuit using the `.circuit` file format.

Use the mouse wheel to zoom, canvas scrollbars or panning to navigate, and Fit Circuit to display the complete schematic. R and Shift+R rotate the selected component; Delete removes the selected component or wire. Escape cancels an unfinished editing operation.

## Sample circuits

The application includes built-in examples and external samples covering:

- Voltage dividers, RC and RL charging, RLC networks and filters.
- Diode rectification, Zener regulation, LED circuits and transistor switching.
- Discrete RC traffic lights and transistor oscillators.
- BC547 audio amplification, adjustable treble filtering and passive speaker crossovers.
- Op-amp voltage followers, inverting and non-inverting amplifiers.
- Diamond bridge rectifiers, smoothing capacitors and AC/DC meter demonstrations.
- Ideal 60 V / 30 A supplies with resistive loads and current limiting.
- Experimental 230 V AC to 0–60 V DC / 30 A bench power supply.

Additional `.circuit` files can be placed in `JollyCircuitSimulator/Samples` or its subdirectories. Samples are copied to the build and publish output. Restart the application after adding external samples beside the executable to refresh the sample list.

## Experimental bench power supply

The bench PSU sample combines a 230 V AC source, ideal 230:55 V transformer, four-diode diamond bridge, 100,000 µF smoothing capacitor, reference and auxiliary supplies, two potentiometers, op-amps, a controlled CV/CC regulator and output meters.

The intended output range is 0–60 V with an adjustable 0–30 A current limit. The regulator is an idealised behavioural model, not a discrete switching converter. Its input power consumption is not modelled. Potentiometer-controlled regulation in the complete sample is currently not working as intended and requires further investigation.

## Project structure

```text
JollyCircuitSimulator.slnx
JollyCircuitSimulator/
    Controls/       Schematic, toolbox symbols, viewport, scope and rotary controls
    Models/         Circuit data, solver, sample discovery and audio handling
    ViewModels/     Application state, editing commands and simulation control
    Samples/        External circuit examples
    Themes/         WPF styling
    Resources/      Application icon
SolverTests/        Standalone solver regression test program
```

## Testing

Run the standalone solver regression program with:

```powershell
dotnet run --project SolverTests/SolverTests.csproj -c Release
```

The test project references the circuit and sample models directly. Windows UI behaviour and numerical accuracy require continued validation; this README does not certify that all regression tests pass.

## Known limitations and future development

- Improve live voltage and current adjustment in the experimental bench PSU.
- Introduce circular, directly adjustable potentiometer symbols on the schematic.
- Further validate component dragging, wire routing and canvas navigation.
- Improve convergence and diagnostics for floating circuits, redundant ideal constraints and nonlinear switching circuits.
- Develop realistic power-stage, PWM, switching regulator, power consumption and thermal models.
- Expand component models and numerical regression coverage.

## Safety

JollyCircuitSimulator is an educational and experimental software project. Its models and sample circuits are not validated electrical construction designs. In particular, the 230 V mains and high-current PSU examples must not be used as instructions for building physical power supplies.
