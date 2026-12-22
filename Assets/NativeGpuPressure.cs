using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using EntropyIncluded;
using UnityEngine;
using UnityEngine.Rendering;

// Hybrid pressure accelerator for Unity 2022.3. GPU float32 solves a correction;
// the engine independently verifies/refines it in float64 before using it.
public sealed class NativeGpuPressure : IPressureAccelerator
{
    [StructLayout(LayoutKind.Sequential)] private struct F4
    { public float x,y,z,w; public F4(float x,float y,float z,float w) { this.x=x;this.y=y;this.z=z;this.w=w; } }
    [StructLayout(LayoutKind.Sequential)] private struct I4 { public int x,y,z,w; }
    [StructLayout(LayoutKind.Sequential)] private struct I2 { public int x,y; }
    public bool IsAvailable { get; private set; }
    public bool RequiresFramePumping { get { return true; } }
    public string Status { get; private set; }
    public bool HasResult { get; private set; }
    public double[] Correction { get; private set; }
    public int LastIterations { get; private set; }
    public double LastMilliseconds { get; private set; }
    public int MinimumCellCount;
    private ComputeShader shader;
    private ComputeBuffer fieldsBuffer, matrixBuffer, neighboursBuffer, componentBuffer, membersBuffer, rangesBuffer,
        meansBuffer, partialsBuffer, controlBuffer, outputBuffer;
    private F4[] fields, matrix, control;
    private I4[] neighbours;
    private I2[] ranges;
    private int[] members, offsets;
    private float[] result, stats = new float[8];
    private int count, groups;
    private int means, initialize, multiply, denominator, alpha, update, project, dot, initialDot, beta, direction, output;
    private bool disposed, readbackPending;
    private AsyncGPUReadbackRequest request;

    public NativeGpuPressure(bool automatic)
    {
        MinimumCellCount = automatic ? 2048 : 0;
        try
        {
#if UNITY_WEBGL
            Status = "CPU: this GPU backend targets standalone builds";
            return;
#else
            if (!SystemInfo.supportsComputeShaders) { Status = "CPU: compute shaders unsupported"; return; }
            if (!SystemInfo.supportsAsyncGPUReadback) { Status = "CPU: asynchronous GPU readback unsupported"; return; }
            ComputeShader asset = Resources.Load<ComputeShader>("EntropyPressure");
            if (asset == null) { Status = "CPU: EntropyPressure.compute is missing"; return; }
            shader = UnityEngine.Object.Instantiate(asset);
            means = shader.FindKernel("ComponentMeans"); initialize = shader.FindKernel("InitializeDirection");
            multiply = shader.FindKernel("ApplyMatrix"); denominator = shader.FindKernel("ReduceDenominator");
            alpha = shader.FindKernel("FinalizeAlpha"); update = shader.FindKernel("UpdateSolution");
            project = shader.FindKernel("ProjectZ"); dot = shader.FindKernel("ReduceDot");
            initialDot = shader.FindKernel("FinalizeInit"); beta = shader.FindKernel("FinalizeBeta");
            direction = shader.FindKernel("UpdateDirection"); output = shader.FindKernel("WriteResult");
            IsAvailable = true; Status = "GPU ready: " + SystemInfo.graphicsDeviceName;
#endif
        }
        catch (Exception ex) { Disable("initialization: " + ex.Message); }
    }
    public void Disable(string reason) { IsAvailable = false; HasResult = false; Status = "CPU fallback: " + reason; }
    private bool Ensure(int n)
    {
        try
        {
            if (count == n && fieldsBuffer != null) return true;
            ReleaseBuffers(); count = n; groups = (n + 127) / 128;
            fields = new F4[n*2]; matrix = new F4[n*2]; neighbours = new I4[n];
            members = new int[n]; offsets = new int[n]; ranges = new I2[n]; result = new float[n]; Correction = new double[n];
            control = new F4[2];
            fieldsBuffer = new ComputeBuffer(n*2,16); matrixBuffer = new ComputeBuffer(n*2,16);
            neighboursBuffer = new ComputeBuffer(n,16); componentBuffer = new ComputeBuffer(n,4); membersBuffer = new ComputeBuffer(n,4);
            rangesBuffer = new ComputeBuffer(n,8); meansBuffer = new ComputeBuffer(n,8); partialsBuffer = new ComputeBuffer(groups,16);
            controlBuffer = new ComputeBuffer(2,16); outputBuffer = new ComputeBuffer(n,4);
            return true;
        }
        catch (Exception ex) { Disable("allocation: " + ex.Message); return false; }
    }
    private void Bind(int kernel, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            ComputeBuffer buffer = names[i] == "_Fields" ? fieldsBuffer : names[i] == "_Matrix" ? matrixBuffer :
                names[i] == "_Neighbours" ? neighboursBuffer : names[i] == "_Component" ? componentBuffer :
                names[i] == "_Members" ? membersBuffer : names[i] == "_Ranges" ? rangesBuffer : names[i] == "_Means" ? meansBuffer :
                names[i] == "_Partials" ? partialsBuffer : names[i] == "_Control" ? controlBuffer : outputBuffer;
            shader.SetBuffer(kernel,names[i],buffer);
        }
    }
    private bool Upload(PressureProblem p)
    {
        try
        {
            fieldsBuffer.SetData(fields); matrixBuffer.SetData(matrix); neighboursBuffer.SetData(neighbours);
            componentBuffer.SetData(p.Component); membersBuffer.SetData(members); rangesBuffer.SetData(ranges);
            control[0] = new F4(0,0,0,0); control[1] = new F4(0,(float)Math.Max(1e-30,p.Tolerance * 0.5),0,0);
            controlBuffer.SetData(control);
            shader.SetInt("_Count",count); shader.SetInt("_ComponentCount",p.ComponentCount); shader.SetInt("_GroupCount",groups);
            Bind(means,"_Fields","_Matrix","_Members","_Ranges","_Means","_Control");
            Bind(initialize,"_Fields","_Component","_Means","_Control");
            Bind(multiply,"_Fields","_Matrix","_Neighbours","_Component","_Means","_Control");
            Bind(denominator,"_Fields","_Partials","_Control"); Bind(alpha,"_Partials","_Control");
            Bind(update,"_Fields","_Matrix","_Control"); Bind(project,"_Fields","_Component","_Means","_Control");
            Bind(dot,"_Fields","_Partials","_Control"); Bind(initialDot,"_Partials","_Control");
            Bind(beta,"_Partials","_Control"); Bind(direction,"_Fields","_Control"); Bind(output,"_Fields","_Output");
            shader.Dispatch(means,p.ComponentCount,1,1); shader.Dispatch(initialize,groups,1,1);
            shader.Dispatch(dot,groups,1,1); shader.Dispatch(initialDot,1,1,1);
            return true;
        }
        catch (Exception ex) { Disable("upload/dispatch: " + ex.Message); return false; }
    }
    private bool DispatchIteration(int components)
    {
        try
        {
            shader.Dispatch(means,components,1,1); shader.Dispatch(multiply,groups,1,1);
            shader.Dispatch(denominator,groups,1,1); shader.Dispatch(alpha,1,1,1);
            shader.Dispatch(update,groups,1,1); shader.Dispatch(means,components,1,1);
            shader.Dispatch(project,groups,1,1); shader.Dispatch(dot,groups,1,1);
            shader.Dispatch(beta,1,1,1); shader.Dispatch(direction,groups,1,1);
            return true;
        }
        catch (Exception ex) { Disable("dispatch: " + ex.Message); return false; }
    }
    private bool Readback(ComputeBuffer buffer)
    {
        try { request = AsyncGPUReadback.Request(buffer); readbackPending = true; return true; }
        catch (Exception ex) { Disable("readback request: " + ex.Message); return false; }
    }
    private bool CopyReadback(float[] destination)
    {
        try
        {
            readbackPending = false;
            if (request.hasError) { Disable("GPU readback failed"); return false; }
            // Copy immediately: Unity readback data has a limited lifetime.
            request.GetData<float>().CopyTo(destination); return true;
        }
        catch (Exception ex) { Disable("readback data: " + ex.Message); return false; }
    }
    private bool SubmitResult()
    {
        try { shader.Dispatch(output,groups,1,1); return Readback(outputBuffer); }
        catch (Exception ex) { Disable("result dispatch: " + ex.Message); return false; }
    }
    public IEnumerable<int> Solve(PressureProblem p)
    {
        HasResult = false; LastIterations = 0; LastMilliseconds = 0;
        if (!IsAvailable || disposed) yield break;
        if (p.Count < MinimumCellCount) { Status = "CPU: small grid avoids GPU transfer overhead"; yield break; }
        if (p.ComponentCount < 1 || p.ComponentCount > 65535) { Status = "CPU: unsupported GPU component count"; yield break; }
        if (!Ensure(p.Count)) yield break;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Array.Clear(offsets,0,offsets.Length);
        for (int i = 0; i < count; i++)
        {
            if ((i & 127) == 0) yield return 0;
            int c = p.Component[i];
            double inverseMass = c >= 0 ? 1 / p.ComponentDiagonal[c] : 0;
            matrix[2*i] = new F4((float)p.MassDiagonal[i],(float)p.Diagonal[i],(float)inverseMass,0);
            matrix[2*i+1] = new F4(0,0,0,0); neighbours[i] = new I4 { x=-1,y=-1,z=-1,w=-1 };
            fields[2*i] = new F4(0,(float)p.Residual[i],(float)(p.Residual[i] / p.Diagonal[i]),0); fields[2*i+1] = new F4(0,0,0,0);
            ranges[i] = new I2(); if (c >= 0) offsets[c]++;
        }
        int next = 0;
        for (int c = 0; c < p.ComponentCount; c++)
        {
            if ((c & 127) == 0) yield return 0;
            int length = offsets[c]; ranges[c] = new I2 { x=next,y=next+length }; offsets[c] = next; next += length;
        }
        for (int i = 0; i < count; i++)
        {
            if ((i & 127) == 0) yield return 0;
            int c = p.Component[i]; if (c < 0) continue;
            members[offsets[c]++] = i; F4 m = matrix[2*i]; m.w = 1f / (ranges[c].y - ranges[c].x); matrix[2*i] = m;
        }
        for (int f = 0; f < p.FaceA.Length; f++)
        {
            if ((f & 127) == 0) yield return 0;
            int a = p.FaceA[f], b = p.FaceB[f]; float weight = (float)(p.DtSquared * p.FaceCoefficient[f]);
            if (weight <= 0) continue;
            I4 na = neighbours[a], nb = neighbours[b]; F4 ma = matrix[2*a+1], mb = matrix[2*b+1];
            if (b == a+1) { na.y=b; nb.x=a; ma.y=weight; mb.x=weight; }
            else { na.w=b; nb.z=a; ma.w=weight; mb.z=weight; }
            neighbours[a]=na; neighbours[b]=nb; matrix[2*a+1]=ma; matrix[2*b+1]=mb;
        }
        Status = "GPU pressure: uploading"; if (!Upload(p)) yield break;
        for (int batch = 0; batch < 32; batch++)
        {
            for (int iteration = 0; iteration < 16; iteration++)
            { if (!DispatchIteration(p.ComponentCount)) yield break; yield return 0; }
            Status = "GPU pressure: waiting for batch " + (batch+1);
            if (!Readback(controlBuffer)) yield break;
            while (!request.done)
            {
                if (Elapsed(started) > 15000) { Disable("GPU response timed out"); yield break; }
                yield return -1; // Frame scheduler must not spin while the GPU is busy.
            }
            if (!CopyReadback(stats)) yield break;
            LastIterations = (int)stats[6];
            if (stats[3] != 0) break;
        }
        if (!SubmitResult()) yield break;
        while (!request.done)
        {
            if (Elapsed(started) > 15000) { Disable("GPU result timed out"); yield break; }
            yield return -1;
        }
        if (!CopyReadback(result)) yield break;
        for (int i = 0; i < count; i++)
        {
            if ((i & 127) == 0) yield return 0;
            if (float.IsNaN(result[i]) || float.IsInfinity(result[i])) { Disable("non-finite GPU result"); yield break; }
            Correction[i] = result[i];
        }
        HasResult = true; LastMilliseconds = Elapsed(started);
        Status = "GPU pressure: " + LastIterations + " iterations, CPU verification pending";
    }
    private static double Elapsed(long started)
    { return (System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency; }
    private void ReleaseBuffers()
    {
        if (readbackPending)
        { try { if (!request.done) request.WaitForCompletion(); } catch { } readbackPending = false; }
        if (fieldsBuffer != null) fieldsBuffer.Release(); if (matrixBuffer != null) matrixBuffer.Release();
        if (neighboursBuffer != null) neighboursBuffer.Release(); if (componentBuffer != null) componentBuffer.Release();
        if (membersBuffer != null) membersBuffer.Release(); if (rangesBuffer != null) rangesBuffer.Release();
        if (meansBuffer != null) meansBuffer.Release(); if (partialsBuffer != null) partialsBuffer.Release();
        if (controlBuffer != null) controlBuffer.Release(); if (outputBuffer != null) outputBuffer.Release();
        fieldsBuffer=matrixBuffer=neighboursBuffer=componentBuffer=membersBuffer=rangesBuffer=meansBuffer=partialsBuffer=controlBuffer=outputBuffer=null;
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true; IsAvailable = false; HasResult = false;
        ReleaseBuffers(); if (shader != null) UnityEngine.Object.Destroy(shader); shader = null;
    }
}
