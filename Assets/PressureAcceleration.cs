using System;
using System.Collections.Generic;

namespace EntropyIncluded
{
    // Optional accelerator contract; the simulation remains independent of Unity.
    // All arrays are read-only inputs for the duration of Solve. The result is a
    // correction to the pressure perturbation, never the ~100 kPa background.
    public sealed class PressureProblem
    {
        public int Count, ComponentCount;
        public int[] FaceA, FaceB, Component;
        public double[] MassDiagonal, Diagonal, FaceCoefficient, ComponentDiagonal, Residual;
        public double DtSquared, Tolerance;
    }
    public interface IPressureAccelerator : IDisposable
    {
        bool IsAvailable { get; }
        bool RequiresFramePumping { get; }
        string Status { get; }
        bool HasResult { get; }
        double[] Correction { get; }
        int LastIterations { get; }
        double LastMilliseconds { get; }
        IEnumerable<int> Solve(PressureProblem problem);
        void Disable(string reason);
    }
}
