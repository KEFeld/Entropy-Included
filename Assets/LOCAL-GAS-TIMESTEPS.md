# Local gas transport and liquid overlays

Gas transport now uses local, dyadic face timesteps in gameplay mode. The world
keeps a shared macro interval (up to MaximumStep, currently 0.25 simulated seconds)
for implicit momentum/pressure, heat, water, equipment, chemistry and colonists.
Fast gas transport no longer forces every system and every pocket onto a tiny
world timestep.

Each open gas face gets a transport step from its volumetric advection/diffusion
rate and TransportFraction, refined by powers of two up to 256 subdivisions. A
one-cell halo receives intermediate refinement. Calm faces advance once while
fast faces advance repeatedly, including within one connected chamber. Empty
faces remain scheduled so expanding gas can enter them. Bucket lists avoid
scanning all faces at every fine tick.

Every face reads both live neighbours and exchanges identical opposite quantities
of every species and total energy. A positive exponential two-cell update avoids
negative trace species; a common conservative energy limiter bounds internal
energy even when maximum refinement is reached. Pressure work uses the same
integrated flux as transport. Fog and its dissolved nutrients use the local clock.
Edits, hatches and changing gas volumes are reflected in the next macro step.
Velocity backtracing and viscosity sampling also respect disconnected regions.

This is deliberately operator-split game physics: pressure/momentum are still
solved at shared intervals, NOT independently subcycled for every face or chamber.
Fast transients will differ from the older global tiny-step solution. Pressure
communication inside a connected region remains global. All regions reach the
same simulation time before devices, saving, edits and rendering snapshots run.
The physical/reference mode (GameplayMode=false) retains the original timestep
path. The GridManager inspector's localGasTimesteps switch allows comparisons in
gameplay mode; save schema 15 preserves that setting and upgrades earlier saves.

Performance inspection now shows connected gas regions, active transport faces,
actual face updates, and maximum local subdivisions. Current element inventories,
mass/energy budgets, vacuum stability, hatch reconnection, saves and one-slice
frame pumping are covered by automated checks. A synthetic 66x12 jet benchmark
showed roughly 56x (disconnected calm chamber) and 11x (connected calm area) lower
CPU time over 0.25 simulated seconds on the test host; these are not Unity or
whole-game performance guarantees or equal-accuracy comparisons.

Temperature, pressure and flow overlays now color water, falling drops/streams,
partial ice and magma. Smooth liquid surfaces, highlights, brightness ripples,
bubbles, drop rims and ice veins distinguish phases without replacing the overlay
hue. Materials and gas composition views retain familiar water/magma colors.
The shader still needs visual verification in Unity; no Unity renderer was
available in this environment.
