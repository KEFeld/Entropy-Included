using System;

namespace EntropyIncluded
{
    // Staggered-grid momentum + implicit variable-density pressure solve.
    // The acoustic response is treated implicitly; the timestep follows material
    // transport, not the speed of sound. This is a low-speed sandbox model.
    internal sealed class GasFlowSolver
    {
        private readonly EntropySimulation world;
        private readonly int[] a, b, dy, left, right, bottom, top, component, queue;
        private readonly double[] area, rho, coefficient, massDiagonal, diagonal;
        private readonly double[] predicted, residual, direction, product, preconditioned;
        private readonly double[] componentPressure, componentVolume, componentMass;
        private readonly double[] componentDiagonal, componentBackground, componentSum, factor, triangular;
        private readonly int[] componentCells;
        private int componentCount;
        public int ComponentCount {get{return componentCount;}}
        private readonly PressureProblem acceleratorProblem = new PressureProblem();
        public readonly double[] Velocity, Candidate, Pressure, U, V, Kinetic;
        private double dtSquared;
        private bool initialized;
        public int Iterations { get; private set; }
        public double Residual { get; private set; }
        public double TotalKinetic
        { get { double sum = 0; for (int i = 0; i < Kinetic.Length; i++) sum += Kinetic[i]; return sum; } }

        public GasFlowSolver(EntropySimulation world, int[] faceA, int[] faceB, int[] faceDY)
        {
            this.world = world; a = faceA; b = faceB; dy = faceDY;
            int n = world.Cells.Length, nf = a.Length;
            Velocity = new double[nf]; Candidate = new double[nf]; Pressure = new double[n];
            U = new double[n]; V = new double[n]; Kinetic = new double[n];
            area = new double[nf]; rho = new double[nf]; coefficient = new double[nf]; predicted = new double[nf];
            massDiagonal = new double[n]; diagonal = new double[n]; residual = new double[n];
            direction = new double[n]; product = new double[n]; preconditioned = new double[n];
            component = new int[n]; queue = new int[n]; componentPressure = new double[n];
            componentVolume = new double[n]; componentMass = new double[n];
            componentDiagonal = new double[n]; componentBackground = new double[n]; componentSum = new double[n];
            componentCells = new int[n]; factor = new double[n]; triangular = new double[n];
            left = new int[n]; right = new int[n]; bottom = new int[n]; top = new int[n];
            for (int i = 0; i < n; i++) left[i] = right[i] = bottom[i] = top[i] = -1;
            for (int f = 0; f < nf; f++)
                if (dy[f] == 0) { right[a[f]] = f; left[b[f]] = f; }
                else { top[a[f]] = f; bottom[b[f]] = f; }
        }
        public void Prepare(double[] eosPressure, double[] volume)
        { foreach (int slice in PrepareSlices(eosPressure, volume)) { } }
        public System.Collections.Generic.IEnumerable<int> PrepareSlices(double[] eosPressure, double[] volume)
        {
            int sliceCounter = 0;
            int n = world.Cells.Length;world.PrepareAirMovers();
            for (int i = 0; i < n; i++) { if ((++sliceCounter & 127) == 0) yield return 0; component[i] = -1; }
            for (int f = 0; f < a.Length; f++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                CellState ca = world.Cells[a[f]], cb = world.Cells[b[f]];
                double open = ca.IsSolid || cb.IsSolid ? 0 : Math.Min(volume[a[f]], volume[b[f]]) / world.CellVolume;
                // A pool occupies the floor of its cell. Its headspace can
                // communicate sideways and upward, but not down through water.
                if (open<=CellState.MinimumFlowVoid ||
                    world.GameplayMode && dy[f]>0 &&
                    cb.BulkWater/PhysicsData.WaterDensity+cb.CryogenicVolume>world.CellVolume*CellState.MinimumFlowVoid)
                    open=0;
                AirMover edge=world.EdgeMover(f);if(edge!=null && edge.IsHatch && !edge.HatchOpen)open=0;
                if(edge!=null && !edge.IsHatch && edge.SealedMachine)open=0;
                area[f] = world.CellSize * world.CellSize * open * open;
                if (area[f] == 0) Velocity[f] = 0;
            }
            // Each sealed gas region has its own bulk pressure/compressibility.
            // This also avoids giving a vacuum cell an arbitrary huge compliance.
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                if (world.Cells[i].IsSolid || volume[i]<=world.CellVolume*CellState.MinimumFlowVoid || component[i] >= 0) continue;
                int first = 0, last = 0; queue[last++] = i; component[i] = count;
                double pv = 0, v = 0, mass = 0;
                while (first < last)
                {
                if ((++sliceCounter & 127) == 0) yield return 0;

                    int c = queue[first++]; pv += eosPressure[c] * volume[c]; v += volume[c]; mass += world.Cells[c].GasMass;
                    Enqueue(c, left[c], count, ref last); Enqueue(c, right[c], count, ref last);
                    Enqueue(c, bottom[c], count, ref last); Enqueue(c, top[c], count, ref last);
                }
                componentPressure[count] = pv / Math.Max(1e-20, v);
                componentMass[count] = mass; componentVolume[count] = v; componentCells[count] = last; count++;
            }
            componentCount = count;
            for (int i = 0; i < n; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                CellState c = world.Cells[i];
                if (!initialized || !PhysicsData.Finite(Pressure[i])) Pressure[i] = eosPressure[i];
                if (component[i]<0) { massDiagonal[i]=1; Pressure[i]=0; continue; }
                double gamma = 1 + c.GasMoles * PhysicsData.R / Math.Max(1e-20, c.HeatCapacity);
                double bulk = Math.Max(100, componentPressure[component[i]]) * Math.Min(1.67, gamma);
                massDiagonal[i] = volume[i] / bulk;
            }
            for (int f = 0; f < a.Length; f++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                if (area[f] == 0) { coefficient[f] = 0; continue; }
                int ca = a[f], cb = b[f], group = component[ca];
                double density = 0.5 * (world.Cells[ca].GasMass / volume[ca] + world.Cells[cb].GasMass / volume[cb]);
                rho[f] = Math.Max(Math.Max(1e-6, 0.01 * componentMass[group] / componentVolume[group]), density);
                coefficient[f] = area[f] / (rho[f] * world.CellSize);
            }
            initialized = true;
        
        }
        private void Enqueue(int c, int face, int group, ref int last)
        {
            if (face < 0 || area[face] <= 0) return;
            int other = a[face] == c ? b[face] : a[face];
            if (component[other] < 0) { component[other] = group; queue[last++] = other; }
        }
        public double OpenArea(int face) { return area[face]; }
        public void EnsureInitialized()
        {
            if (initialized) return;
            for (int i = 0; i < Pressure.Length; i++) Pressure[i] = world.Cells[i].Pressure(world.CellVolume);
            initialized = true;
        }
        public void Predict(double dt, double[] eosPressure)
        { foreach (int slice in PredictSlices(dt, eosPressure)) { } }
        public System.Collections.Generic.IEnumerable<int> PredictSlices(double dt, double[] eosPressure)
        {
            int sliceCounter = 0;
            world.PrepareAirMovers();
            world.LastPressureBackend = "CPU"; world.LastGpuIterations = 0; world.LastGpuMilliseconds = 0;
            dtSquared = dt * dt;
            Array.Clear(componentDiagonal, 0, componentCount); Array.Clear(componentBackground, 0, componentCount);
            Array.Clear(componentSum, 0, componentCount);
            for (int i = 0; i < diagonal.Length; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                int group = component[i]; if (group < 0) continue;
                componentDiagonal[group] += massDiagonal[i];
                componentBackground[group] += massDiagonal[i] * eosPressure[i];
                componentSum[group] += Pressure[i];
            }
            for (int g = 0; g < componentCount; g++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;
 componentBackground[g] /= componentDiagonal[g]; componentSum[g] /= componentCells[g]; }
            for (int i = 0; i < diagonal.Length; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                int group = component[i]; diagonal[i] = massDiagonal[i];
                residual[i] = group < 0 ? 0 : massDiagonal[i] * (eosPressure[i] - componentBackground[group]);
                Pressure[i] = group < 0 ? 0 : Pressure[i] - componentSum[group];
            }
            for (int f = 0; f < a.Length; f++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                if (area[f] <= 0) { predicted[f] = Candidate[f] = 0; continue; }
                double x = a[f] % world.Width + (dy[f] == 0 ? 0.5 : 0);
                double y = a[f] / world.Width + (dy[f] != 0 ? 0.5 : 0);
                int sampleGroup = component[a[f]];
                double u = Sample(x, y, false, sampleGroup), v = Sample(x, y, true, sampleGroup);
                double backX = x - dt * u / world.CellSize, backY = y - dt * v / world.CellSize;
                double advected = Sample(backX, backY, dy[f] != 0, sampleGroup);
                // Only physical kinematic viscosity; there is no per-tick drag factor.
                double lap = Sample(x + 1, y, dy[f] != 0, sampleGroup) + Sample(x - 1, y, dy[f] != 0, sampleGroup) +
                    Sample(x, y + 1, dy[f] != 0, sampleGroup) + Sample(x, y - 1, dy[f] != 0, sampleGroup) - 4 * Velocity[f];
                double viscous = world.GasViscosity * dt / (world.CellSize * world.CellSize) * lap;
                predicted[f] = advected + viscous - (world.BuoyancyEnabled ? world.Gravity * dt * dy[f] : 0);
                AirMover mover=world.EdgeMover(f);
                double damping=MotorDamping(f,dt);coefficient[f]=area[f]/(rho[f]*world.CellSize*damping);
                if(mover!=null && !mover.IsHatch && mover.Enabled && mover.Integrity>0 && world.WiringEnabled && world.PowerNode(mover)>=0)predicted[f]=(predicted[f]+dt*24*.05*mover.TerminalPolarity*mover.FanVoltage(world.DeviceVoltage(mover))/(rho[f]*world.CellSize))/damping;
                else if(mover!=null && !mover.IsHatch && mover.Enabled && mover.Integrity>0 && !world.WiringEnabled && mover.Mode==AirMoverMode.Pump)predicted[f]+=dt*PhysicsData.Clamp(mover.PressureRisePa,-mover.HeadLimit,mover.HeadLimit)*mover.ElectricalScale/(rho[f]*world.CellSize);
                double flux = area[f] * predicted[f] * dt;
                residual[a[f]] -= flux; residual[b[f]] += flux;
                double weight = dtSquared * coefficient[f]; diagonal[a[f]] += weight; diagonal[b[f]] += weight;
            }
            foreach (int slice in MultiplySlices(Pressure, product)) yield return slice;
            double dot = 0, maxRhs = 0;
            for (int i = 0; i < residual.Length; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;
 residual[i] -= product[i]; maxRhs = Math.Max(maxRhs, Math.Abs(residual[i])); }
            double tolerance = Math.Max(world.CellVolume * dt * 1e-5, maxRhs * 1e-7) * Math.Max(1,world.PressureToleranceMultiplier);
            IPressureAccelerator accelerator = world.PressureAccelerator;
            if (accelerator != null && accelerator.IsAvailable && maxRhs > tolerance)
            {
                PressureProblem p = acceleratorProblem;
                p.Count = Pressure.Length; p.ComponentCount = componentCount; p.FaceA = a; p.FaceB = b;
                p.Component = component; p.MassDiagonal = massDiagonal; p.Diagonal = diagonal;
                p.FaceCoefficient = coefficient; p.ComponentDiagonal = componentDiagonal;
                p.Residual = residual; p.DtSquared = dtSquared; p.Tolerance = tolerance;
                System.Collections.Generic.IEnumerator<int> gpuWork = null;
                try { gpuWork = accelerator.Solve(p).GetEnumerator(); }
                catch (Exception ex) { accelerator.Disable(ex.Message); }
                while (gpuWork != null)
                {
                    bool more = false;
                    try { more = gpuWork.MoveNext(); }
                    catch (Exception ex) { accelerator.Disable(ex.Message); }
                    if (!more) { gpuWork.Dispose(); gpuWork = null; break; }
                    yield return gpuWork.Current;
                }
                double[] correction = accelerator.Correction;
                if (accelerator.HasResult && correction != null && correction.Length == Pressure.Length)
                {
                    bool finite = true;
                    for (int i = 0; i < correction.Length; i++)
                    { if ((++sliceCounter & 127) == 0) yield return 0; if (!PhysicsData.Finite(correction[i])) finite = false; }
                    if (finite)
                    {
                        foreach (int slice in MultiplySlices(correction, product)) yield return slice;
                        double after = 0;
                        for (int i = 0; i < residual.Length; i++)
                        { if ((++sliceCounter & 127) == 0) yield return 0; after = Math.Max(after, Math.Abs(residual[i] - product[i])); }
                        if (PhysicsData.Finite(after) && after <= maxRhs * 1.001)
                        {
                            for (int i = 0; i < Pressure.Length; i++)
                            { if ((++sliceCounter & 127) == 0) yield return 0; Pressure[i] += correction[i]; residual[i] -= product[i]; }
                            maxRhs = after; world.LastPressureBackend = "GPU + CPU check";
                            world.LastGpuIterations = accelerator.LastIterations; world.LastGpuMilliseconds = accelerator.LastMilliseconds;
                        }
                        else accelerator.Disable("double-precision residual check rejected the GPU result");
                    }
                    else accelerator.Disable("non-finite GPU correction");
                }
            }
            if (maxRhs > tolerance)
            {
                foreach (int slice in BuildPreconditionerSlices()) yield return slice;
                foreach (int slice in PreconditionSlices()) yield return slice;
                for (int i = 0; i < residual.Length; i++)
                {
                    if ((++sliceCounter & 127) == 0) yield return 0;
                    direction[i] = preconditioned[i]; dot += residual[i] * preconditioned[i];
                }
            }
            // Residual is a volume. Scale the absolute tolerance with dt so it
            // represents a divergence tolerance (~1e-5/s), not a fixed number
            // that over-solves tiny, disconnected pockets down to roundoff.
            Iterations = 0; Residual = maxRhs;
            for (; Iterations < 160 && Residual > tolerance && dot > 1e-40; Iterations++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                foreach (int slice in MultiplySlices(direction, product)) yield return slice;
                double denominator = 0;
                for (int i = 0; i < product.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; denominator += direction[i] * product[i]; }
                if (denominator <= 1e-40) break;
                double alpha = dot / denominator;
                Residual = 0;
                for (int i = 0; i < residual.Length; i++)
                {
                if ((++sliceCounter & 127) == 0) yield return 0;

                    Pressure[i] += alpha * direction[i]; residual[i] -= alpha * product[i];
                    Residual = Math.Max(Residual, Math.Abs(residual[i]));
                }
                foreach (int slice in PreconditionSlices()) yield return slice; double nextDot = 0;
                for (int i = 0; i < residual.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; nextDot += residual[i] * preconditioned[i]; }
                double beta = nextDot / dot;
                for (int i = 0; i < direction.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; direction[i] = preconditioned[i] + beta * direction[i]; }
                dot = nextDot;
            }
            Array.Clear(componentSum, 0, componentCount);
            for (int i = 0; i < Pressure.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; if (component[i] >= 0)
                componentSum[component[i]] += massDiagonal[i] * Pressure[i]; }
            for (int i = 0; i < Pressure.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; if (component[i] >= 0)
                Pressure[i] += componentBackground[component[i]] - componentSum[component[i]] / componentDiagonal[component[i]]; }
            for (int f = 0; f < a.Length; f++)
                { if ((++sliceCounter & 127) == 0) yield return 0; Candidate[f] = area[f] > 0 ? predicted[f] + dt / (rho[f] * world.CellSize * MotorDamping(f,dt)) * (Pressure[a[f]] - Pressure[b[f]]) : 0;
                    AirMover driver=world.EdgeMover(f);
                    if(driver!=null && !driver.IsHatch && driver.Enabled && driver.Integrity>0 && driver.Mode==AirMoverMode.Pump && !world.WiringEnabled && area[f]>0)Candidate[f]=PhysicsData.Clamp(Candidate[f],-driver.VolumePerSecond/area[f],driver.VolumePerSecond/area[f]);
                    if(world.GameplayMode)
                    {
                        // The pressure projection is not a coupled total-energy
                        // solve. Bound its proposed velocity before advecting gas
                        // or converting internal energy into kinetic energy.
                        double limit=Math.Min(ThermalSpeedLimit(a[f]),ThermalSpeedLimit(b[f]));
                        Candidate[f]=PhysicsData.Clamp(Candidate[f],-limit,limit);
                    }
                    if(driver!=null && !driver.IsHatch && driver.Enabled && driver.Integrity>0 && world.WiringEnabled && world.PowerNode(driver)>=0)driver.TerminalCurrent=.05*(24*Candidate[f]*area[f]-driver.TerminalPolarity*driver.FanVoltage(world.DeviceVoltage(driver)));
                }

            for(int f=0;f<a.Length;f++)
            {
                if((f&127)==0)yield return 0;
                AirMover m=world.EdgeMover(f);if(m==null || m.IsHatch || !m.Enabled || (world.WiringEnabled || m.Mode!=AirMoverMode.Turbine) || area[f]<=0)continue;
                double old=Candidate[f],energy=CandidateKinetic(a[f])+CandidateKinetic(b[f]);
                Candidate[f]/=1+dt*m.Drag/(rho[f]*world.CellSize);
                double removed=energy-CandidateKinetic(a[f])-CandidateKinetic(b[f]);
                if(removed<0)Candidate[f]=old;else m.RecoveredWork=removed;
            }
        }

        private double CandidateKinetic(int i)
        {
            double u=.5*((left[i]<0?0:Candidate[left[i]])+(right[i]<0?0:Candidate[right[i]]));
            double v=.5*((bottom[i]<0?0:Candidate[bottom[i]])+(top[i]<0?0:Candidate[top[i]]));
            return .5*world.Cells[i].GasMass*(u*u+v*v);
        }
        private double ThermalSpeedLimit(int i)
        {
            CellState c=world.Cells[i];
            if(c.IsSolid)return 0;
            if(c.GasMass<1e-15)return 100;
            double capacity=0;for(int species=0;species<PhysicsData.GasCount;species++)capacity+=c.Moles[species]*PhysicsData.MolarCv[species];
            return Math.Min(100,Math.Sqrt(Math.Max(0,0.05*capacity*Math.Max(1,c.Temperature)/c.GasMass)));
        }
        private void Multiply(double[] x, double[] output)
        { foreach (int slice in MultiplySlices(x, output)) { } }
        private System.Collections.Generic.IEnumerable<int> MultiplySlices(double[] x, double[] output)
        {
            int sliceCounter = 0;
            // Eliminate each chamber's uniform pressure mode analytically. The
            // remaining symmetric operator has only zero-mean pressure variations.
            Array.Clear(componentSum, 0, componentCount);
            for (int i = 0; i < x.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; if (component[i] >= 0) componentSum[component[i]] += massDiagonal[i] * x[i]; }
            for (int i = 0; i < output.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; output[i] = component[i] < 0 ? x[i] :
                massDiagonal[i] * (x[i] - componentSum[component[i]] / componentDiagonal[component[i]]); }
            for (int f = 0; f < a.Length; f++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                double value = dtSquared * coefficient[f] * (x[a[f]] - x[b[f]]);
                output[a[f]] += value; output[b[f]] -= value;
            }
        
        }
        private double Weight(int face) { return face < 0 ? 0 : -dtSquared * coefficient[face]; }
        private void BuildPreconditioner()
        { foreach (int slice in BuildPreconditionerSlices()) { } }
        private System.Collections.Generic.IEnumerable<int> BuildPreconditionerSlices()
        {
            int sliceCounter = 0;
            // Incomplete Cholesky, with a positive-diagonal safeguard.
            // Reference method: Bridson, Fluid Simulation course notes, PCG/IC(0).
            for (int i = 0; i < factor.Length; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                double e = diagonal[i];
                if (left[i] >= 0)
                {
                    int j = a[left[i]]; double w = Weight(left[i]);
                    e -= w * w * factor[j] * factor[j];
                }
                if (bottom[i] >= 0)
                {
                    int j = a[bottom[i]]; double w = Weight(bottom[i]);
                    e -= w * w * factor[j] * factor[j];
                }
                if (e < 0.25 * diagonal[i]) e = diagonal[i];
                factor[i] = 1 / Math.Sqrt(Math.Max(1e-30, e));
            }
        
        }
        private void Precondition()
        { foreach (int slice in PreconditionSlices()) { } }
        private System.Collections.Generic.IEnumerable<int> PreconditionSlices()
        {
            int sliceCounter = 0;
            for (int i = 0; i < triangular.Length; i++)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                double t = residual[i];
                if (left[i] >= 0) { int j = a[left[i]]; t -= Weight(left[i]) * factor[j] * triangular[j]; }
                if (bottom[i] >= 0) { int j = a[bottom[i]]; t -= Weight(bottom[i]) * factor[j] * triangular[j]; }
                triangular[i] = t * factor[i];
            }
            Array.Clear(componentSum, 0, componentCount);
            for (int i = preconditioned.Length - 1; i >= 0; i--)
            {
                if ((++sliceCounter & 127) == 0) yield return 0;

                double t = triangular[i];
                if (right[i] >= 0) t -= Weight(right[i]) * factor[i] * preconditioned[b[right[i]]];
                if (top[i] >= 0) t -= Weight(top[i]) * factor[i] * preconditioned[b[top[i]]];
                preconditioned[i] = t * factor[i];
                if (component[i] >= 0) componentSum[component[i]] += preconditioned[i];
            }
            for (int i = 0; i < preconditioned.Length; i++) { if ((++sliceCounter & 127) == 0) yield return 0; if (component[i] >= 0)
                preconditioned[i] -= componentSum[component[i]] / componentCells[component[i]]; }
        
        }
        private double MotorDamping(int f,double dt)
        {
            double open=Math.Sqrt(area[f])/world.CellSize;
            double constriction=Math.Max(0,.65-open)/Math.Max(CellState.MinimumFlowVoid,open);
            double drag=12*constriction*constriction;
            AirMover m=world.EdgeMover(f);
            if(m!=null && !m.IsHatch && m.Enabled && m.Integrity>0 && world.WiringEnabled && world.PowerNode(m)>=0)
                drag+=24*24*.05*area[f]/(rho[f]*world.CellSize);
            return 1+dt*drag;
        }
        private double Face(int f) { return f >= 0 ? Velocity[f] : 0; }
        private double GridVelocity(int x, int y, bool vertical, int group)
        {
            if (x < 0 || x >= world.Width || y < 0 || y >= world.Height) return 0;
            int face = vertical ? bottom[world.Index(x, y)] : left[world.Index(x, y)];
            // Backtracing and viscosity stencils can reach beyond a wall. A
            // nearby sealed chamber must not supply velocity to this chamber.
            return face >= 0 && area[face] > 0 && component[a[face]] == group ? Velocity[face] : 0;
        }
        private double Sample(double x, double y, bool vertical, int group)
        {
            double gx = x + (vertical ? 0 : 0.5), gy = y + (vertical ? 0.5 : 0);
            int ix = (int)Math.Floor(gx), iy = (int)Math.Floor(gy);
            double fx = gx - ix, fy = gy - iy;
            return (1 - fx) * ((1 - fy) * GridVelocity(ix, iy, vertical, group) + fy * GridVelocity(ix, iy + 1, vertical, group)) +
                fx * ((1 - fy) * GridVelocity(ix + 1, iy, vertical, group) + fy * GridVelocity(ix + 1, iy + 1, vertical, group));
        }
        public void LoadState(double[] velocities, double[] pressures)
        {
            Array.Copy(velocities, Velocity, Velocity.Length); Array.Copy(velocities, Candidate, Candidate.Length);
            Array.Copy(pressures, Pressure, Pressure.Length); initialized = true;
            for (int i = 0; i < U.Length; i++) RefreshCell(i);
        }
        public void Commit() { Array.Copy(Candidate, Velocity, Candidate.Length); }
        public double RefreshCell(int i)
        {
            double old = Kinetic[i];
            U[i] = 0.5 * (Face(left[i]) + Face(right[i])); V[i] = 0.5 * (Face(bottom[i]) + Face(top[i]));
            if (!world.Cells[i].AllowsRoomAirflow(world.CellVolume)) U[i] = V[i] = 0;
            Kinetic[i] = 0.5 * world.Cells[i].GasMass * (U[i] * U[i] + V[i] * V[i]);
            return Kinetic[i] - old;
        }
        public double ClearAt(int i)
        {
            ClearFace(left[i]); ClearFace(right[i]); ClearFace(bottom[i]); ClearFace(top[i]);
            double delta = RefreshCell(i);
            if (i % world.Width > 0) delta += RefreshCell(i - 1);
            if (i % world.Width + 1 < world.Width) delta += RefreshCell(i + 1);
            if (i >= world.Width) delta += RefreshCell(i - world.Width);
            if (i + world.Width < world.Cells.Length) delta += RefreshCell(i + world.Width);
            Pressure[i] = world.Cells[i].Pressure(world.CellVolume);
            return delta;
        }
        private void ClearFace(int f) { if (f >= 0) Velocity[f] = Candidate[f] = 0; }
    }
}
