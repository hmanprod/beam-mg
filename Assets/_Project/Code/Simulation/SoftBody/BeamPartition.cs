using System;

namespace BeamMG.Simulation.SoftBody
{
    /// <summary>
    /// Composantes connexes du graphe de nodes reliés par les beams intacts.
    /// Sert au détachement visuel des pièces (un sous-ensemble de nodes qui
    /// n'est plus relié au châssis principal devient un débris).
    /// </summary>
    public sealed class BeamPartition
    {
        private int[] _parent = Array.Empty<int>();
        private int[] _size = Array.Empty<int>();

        public int[] ComponentIds { get; private set; } = Array.Empty<int>();
        public int[] ComponentSizes { get; private set; } = Array.Empty<int>();
        public int ComponentCount { get; private set; }
        public int MainComponent { get; private set; }

        public bool IsMain(int node)
        {
            if (node < 0 || node >= ComponentIds.Length)
                return false;
            return ComponentIds[node] == MainComponent;
        }

        public int GetComponent(int node)
        {
            if (node < 0 || node >= ComponentIds.Length)
                return -1;
            return ComponentIds[node];
        }

        public int GetComponentSize(int component)
        {
            if (component < 0 || component >= ComponentSizes.Length)
                return 0;
            return ComponentSizes[component];
        }

        /// <summary>Recalcule les composantes à partir des beams non cassés.</summary>
        public void Recompute(SoftBodyWorld world)
        {
            if (world == null || world.NodeCount == 0)
            {
                ComponentIds = Array.Empty<int>();
                ComponentSizes = Array.Empty<int>();
                ComponentCount = 0;
                MainComponent = 0;
                return;
            }

            int count = world.NodeCount;
            if (_parent.Length < count)
            {
                _parent = new int[count];
                _size = new int[count];
                ComponentIds = new int[count];
            }

            for (int i = 0; i < count; i++)
            {
                _parent[i] = i;
                _size[i] = 1;
                ComponentIds[i] = -1;
            }

            for (int b = 0; b < world.BeamCount; b++)
            {
                SoftBodyBeam beam = world.Beams[b];
                if (beam.IsBroken)
                    continue;

                Union(beam.NodeA, beam.NodeB);
            }

            int components = 0;
            var rootToId = new int[count];
            for (int i = 0; i < count; i++)
                rootToId[i] = -1;

            var sizes = new int[count];
            int maxSize = -1;
            int main = 0;
            for (int i = 0; i < count; i++)
            {
                int root = Find(i);
                int id = rootToId[root];
                if (id < 0)
                {
                    id = components++;
                    rootToId[root] = id;
                }

                ComponentIds[i] = id;
                sizes[id]++;
                if (sizes[id] > maxSize)
                {
                    maxSize = sizes[id];
                    main = id;
                }
            }

            ComponentSizes = new int[components];
            Array.Copy(sizes, ComponentSizes, components);
            ComponentCount = components;
            MainComponent = main;
        }

        private int Find(int x)
        {
            int root = x;
            while (_parent[root] != root)
                root = _parent[root];

            while (_parent[x] != x)
            {
                int next = _parent[x];
                _parent[x] = root;
                x = next;
            }

            return root;
        }

        private void Union(int a, int b)
        {
            int ra = Find(a);
            int rb = Find(b);
            if (ra == rb)
                return;

            if (_size[ra] < _size[rb])
            {
                int swap = ra;
                ra = rb;
                rb = swap;
            }

            _parent[rb] = ra;
            _size[ra] += _size[rb];
        }
    }
}
