using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 벽 허물기 FBX 모델과 재질 로더. 처음 쓸 때 한 번 읽고 캐시한다.
    /// 돌려주는 메시·프리팹·재질은 모두가 같이 쓰는 자산이다 — 호출자는 절대 Destroy하지 않는다
    /// (Resources 자산을 지우면 다음 판이 분홍색·빈 메시가 된다).
    /// </summary>
    public static class BrickWallModels
    {
        public const int BrickVariants = 3;
        public const int ChunkVariants = 4;
        public const int ShardVariants = 3;

        private const string Dir = "TriGrab/BrickWall/";

        private static Mesh[] bricks, chunks, shards;
        private static GameObject pedestal, hammer;
        private static Material prop, propTint, propIron;

        public static Mesh Brick(int variant) => Pick(ref bricks, "Brick", BrickVariants, variant);
        public static Mesh Chunk(int variant) => Pick(ref chunks, "Chunk", ChunkVariants, variant);
        public static Mesh Shard(int variant) => Pick(ref shards, "Shard", ShardVariants, variant);

        public static GameObject Pedestal => pedestal != null ? pedestal : pedestal = Resources.Load<GameObject>(Dir + "Pedestal");
        public static GameObject Hammer => hammer != null ? hammer : hammer = Resources.Load<GameObject>(Dir + "Hammer");

        public static Material Prop => prop != null ? prop : prop = Resources.Load<Material>(Dir + "Materials/BrickWall_Prop");
        public static Material PropTint => propTint != null ? propTint : propTint = Resources.Load<Material>(Dir + "Materials/BrickWall_PropTint");
        public static Material PropIron => propIron != null ? propIron : propIron = Resources.Load<Material>(Dir + "Materials/BrickWall_PropIron");

        private static Mesh Pick(ref Mesh[] cache, string prefix, int count, int variant)
            => Pick(ref cache, count, variant, i =>
            {
                var go = Resources.Load<GameObject>(Dir + prefix + i);
                var mf = go != null ? go.GetComponentInChildren<MeshFilter>() : null;
                return mf != null ? mf.sharedMesh : null;
            });

        //  하나라도 못 읽었으면 캐시하지 않는다 — 다음 호출에 다시 읽는다(실패가 판을 넘어 남지 않게).
        internal static Mesh Pick(ref Mesh[] cache, int count, int variant, System.Func<int, Mesh> load)
        {
            if (cache == null)
            {
                var list = new Mesh[count];
                bool all = true;
                for (int i = 0; i < count; i++)
                {
                    list[i] = load(i);
                    if (list[i] == null) all = false;
                }
                if (!all) return list[((variant % count) + count) % count];
                cache = list;
            }
            return cache[((variant % count) + count) % count];
        }
    }
}
