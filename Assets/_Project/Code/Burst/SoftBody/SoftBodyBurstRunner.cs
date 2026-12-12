using System.Diagnostics;
using BeamMG.Simulation.SoftBody;
using Unity.Collections;
using Unity.Jobs;

namespace BeamMG.Simulation.Burst
{
    /// <summary>Exécute le solveur Burst et mesure le coût par frame.</summary>
    public static class SoftBodyBurstRunner
    {
        public static double Benchmark(SoftBodyWorld world, int frames, float deltaTime)
        {
            int nodeCount = world.NodeCount;
            int beamCount = world.BeamCount;

            var nodes = new NativeArray<SoftBodyNode>(nodeCount, Allocator.TempJob);
            var beams = new NativeArray<SoftBodyBeam>(beamCount, Allocator.TempJob);
            var grounded = new NativeArray<byte>(nodeCount, Allocator.TempJob);
            var maxStrain = new NativeArray<float>(beamCount, Allocator.TempJob);

            try
            {
                for (int i = 0; i < nodeCount; i++)
                    nodes[i] = world.Nodes[i];
                for (int i = 0; i < beamCount; i++)
                    beams[i] = world.Beams[i];

                var job = new SoftBodyStepJob
                {
                    Nodes = nodes,
                    Beams = beams,
                    Grounded = grounded,
                    MaxStrain = maxStrain,
                    Gravity = world.Gravity,
                    GroundHeight = world.GroundHeight,
                    GroundFriction = world.GroundFriction,
                    GroundRestitution = world.GroundRestitution,
                    GlobalDamping = world.GlobalDamping,
                    PlasticCreep = world.PlasticCreep,
                    MaxVelocity = world.MaxVelocity,
                    MaxPosition = world.MaxPosition,
                    Substeps = world.Substeps,
                    Iterations = world.Iterations,
                    Frames = 10,
                    DeltaTime = deltaTime,
                };

                // Compilation Burst + warmup.
                job.Schedule().Complete();

                var stopwatch = Stopwatch.StartNew();
                job.Frames = frames;
                job.Schedule().Complete();
                stopwatch.Stop();

                for (int i = 0; i < nodeCount; i++)
                    world.Nodes[i] = nodes[i];
                for (int i = 0; i < beamCount; i++)
                    world.Beams[i] = beams[i];

                return stopwatch.Elapsed.TotalMilliseconds / frames;
            }
            finally
            {
                nodes.Dispose();
                beams.Dispose();
                grounded.Dispose();
                maxStrain.Dispose();
            }
        }
    }
}
