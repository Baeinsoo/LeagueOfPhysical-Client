using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>사과맨이 지금 하고 있는 짓.</summary>
    public enum ArcheryAppleManAct { Walk, Dance, Proud }

    /// <summary>
    /// 사과맨 한 명의 그림 — 푹신한 보호복에 헬멧을 쓴 콧수염 스턴트 선수, 머리 위 받침과 사과, 발밑 무대.
    /// 원점은 몸 판정 구의 가운데이고, 몸통은 그 구에 맞춘다. 앞(+Z)이 사수 쪽이다. 사과는 몸이 흔들려도 제자리다.
    /// </summary>
    public sealed class ArcheryAppleManFigure
    {
        /// <summary>몸 가운데에서 발바닥까지(m).</summary>
        public const float FootDrop = 1.1f;

        public GameObject Root { get; }

        private readonly List<Material> materials = new List<Material>();
        private readonly int round;
        private readonly Transform body, apple, bite, wheel, sweat;
        private readonly Transform[] arms = new Transform[2], legs = new Transform[2];

        public ArcheryAppleManFigure(int round, float bodyRadius, float appleRadius, float appleRise)
        {
            this.round = round;
            Root = new GameObject("ArcheryAppleMan");
            var suit = Make(new Color(1f, 0.55f, 0.14f));
            var stripe = Make(new Color(1f, 0.93f, 0.8f));
            var helmet = Make(new Color(0.2f, 0.45f, 0.95f));
            var skin = Make(new Color(1f, 0.8f, 0.63f));
            var dark = Make(new Color(0.16f, 0.12f, 0.12f));
            var white = Make(Color.white);
            var red = Make(new Color(0.93f, 0.17f, 0.16f));
            var green = Make(new Color(0.3f, 0.72f, 0.25f));
            var water = Make(new Color(0.45f, 0.8f, 1f));

            float r = bodyRadius;
            body = Group("Body", Root.transform, Vector3.zero);
            Solid(PrimitiveType.Sphere, body, new Vector3(0f, -0.14f, 0f) * (r / 0.65f), new Vector3(1.96f, 1.56f, 1.8f) * r, suit);
            Solid(PrimitiveType.Sphere, body, new Vector3(0f, -0.2f, 0f), new Vector3(2f, 0.42f, 1.84f) * r, stripe);
            Solid(PrimitiveType.Sphere, body, new Vector3(0f, r - 0.42f, 0.02f), Vector3.one * 0.84f, helmet);
            Solid(PrimitiveType.Sphere, body, new Vector3(0f, r - 0.47f, 0.17f), new Vector3(0.62f, 0.52f, 0.62f), skin);
            for (int side = -1; side <= 1; side += 2)
            {
                Solid(PrimitiveType.Sphere, body, new Vector3(side * 0.12f, r - 0.38f, 0.43f), new Vector3(0.17f, 0.2f, 0.08f), white);
                Solid(PrimitiveType.Sphere, body, new Vector3(side * 0.1f, r - 0.39f, 0.47f), Vector3.one * 0.075f, dark);
                Solid(PrimitiveType.Capsule, body, new Vector3(side * 0.1f, r - 0.57f, 0.47f), new Vector3(0.09f, 0.12f, 0.08f), dark,
                      Quaternion.Euler(0f, 0f, side * 68f));   // 콧수염
            }
            Solid(PrimitiveType.Sphere, body, new Vector3(0f, r - 0.49f, 0.5f), Vector3.one * 0.12f, skin);   // 코
            Solid(PrimitiveType.Cylinder, body, new Vector3(0f, r + ArcheryAppleMan.GapM * 0.5f + 0.02f, 0f),
                  new Vector3(0.4f, ArcheryAppleMan.GapM * 0.5f + 0.02f, 0.4f), stripe);                             // 받침

            sweat = Group("Sweat", body, new Vector3(0f, r - 0.25f, 0.3f));
            Solid(PrimitiveType.Sphere, sweat, new Vector3(-0.5f, 0.1f, 0f), new Vector3(0.1f, 0.15f, 0.1f), water);
            Solid(PrimitiveType.Sphere, sweat, new Vector3(0.55f, 0.22f, 0f), new Vector3(0.12f, 0.18f, 0.12f), water);

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                arms[i] = Group("Arm", body, new Vector3(side * 0.52f, 0.02f, 0.05f));
                Solid(PrimitiveType.Capsule, arms[i], new Vector3(0f, -0.26f, 0f), new Vector3(0.24f, 0.27f, 0.24f), suit);
                Solid(PrimitiveType.Sphere, arms[i], new Vector3(0f, -0.56f, 0f), Vector3.one * 0.26f, white);
                legs[i] = Group("Leg", Root.transform, new Vector3(side * (round >= 2 ? 0.44f : 0.24f), round >= 2 ? -0.42f : -0.6f, 0f));
                //  외발자전거는 다리를 벌리고 짧게 — 바퀴가 가려지면 왜 비틀대는지 안 읽힌다.
                if (round >= 2) { legs[i].localScale = new Vector3(0.8f, 0.75f, 0.8f); }
                Solid(PrimitiveType.Capsule, legs[i], new Vector3(0f, -0.18f, 0f), new Vector3(0.26f, 0.22f, 0.26f), suit);
                Solid(PrimitiveType.Sphere, legs[i], new Vector3(0f, -0.41f, 0.08f), new Vector3(0.26f, 0.18f, 0.4f), dark);
            }

            if (round >= 2)
            {
                wheel = Group("Wheel", Root.transform, new Vector3(0f, -FootDrop + 0.34f, 0.1f));
                Solid(PrimitiveType.Cylinder, wheel, Vector3.zero, new Vector3(0.68f, 0.05f, 0.68f), dark, Quaternion.Euler(90f, 0f, 0f));
                Solid(PrimitiveType.Cube, wheel, Vector3.zero, new Vector3(0.56f, 0.07f, 0.13f), stripe);
                Solid(PrimitiveType.Cube, wheel, Vector3.zero, new Vector3(0.07f, 0.56f, 0.13f), stripe);
            }

            apple = Group("Apple", Root.transform, Vector3.up * appleRise);
            Solid(PrimitiveType.Sphere, apple, Vector3.zero, new Vector3(2f, 1.9f, 2f) * appleRadius, red);
            Solid(PrimitiveType.Cylinder, apple, Vector3.up * appleRadius, new Vector3(0.06f, 0.12f, 0.06f), dark);
            Solid(PrimitiveType.Sphere, apple, new Vector3(0.13f, appleRadius + 0.06f, 0f), new Vector3(0.26f, 0.06f, 0.14f), green,
                  Quaternion.Euler(0f, 0f, 20f));

            bite = Group("Bite", arms[1], new Vector3(0f, -0.66f, 0.12f));
            Solid(PrimitiveType.Sphere, bite, Vector3.zero, new Vector3(0.34f, 0.3f, 0.2f), stripe);
            Solid(PrimitiveType.Sphere, bite, new Vector3(0f, 0f, -0.05f), new Vector3(0.37f, 0.33f, 0.18f), red);
            bite.gameObject.SetActive(false);
        }

        /// <summary>
        /// 이번 프레임 자세. <paramref name="heading"/>은 사수가 볼 때 걷는 쪽(+1 오른쪽, −1 왼쪽),
        /// <paramref name="flinch01"/>은 움찔한 세기, <paramref name="ouch01"/>은 몸을 맞아 휘청이는 세기.
        /// </summary>
        public void Pose(ArcheryAppleManAct act, float seconds, float heading, float flinch01, float ouch01)
        {
            float step = round == 0 ? 5f : round == 1 ? 13f : 9f;
            float s = Mathf.Sin(seconds * step);
            bool dance = act == ArcheryAppleManAct.Dance;
            bool proud = act == ArcheryAppleManAct.Proud;
            bool walk = act == ArcheryAppleManAct.Walk;

            float lean = walk ? s * (round == 2 ? 7f : 3f) : dance ? Mathf.Sin(seconds * 11f) * 12f : 0f;
            lean += Mathf.Sin(seconds * 30f) * 9f * ouch01;
            float hop = dance ? Mathf.Abs(Mathf.Sin(seconds * 11f)) * 0.16f : 0f;
            body.localPosition = new Vector3(0f, hop - 0.12f * flinch01, 0f);
            //  몸은 걷는 쪽으로 반쯤 튼다 — 얼굴은 늘 사수에게 보인다.
            body.localRotation = Quaternion.Euler(0f, walk ? -heading * 28f : 0f, lean);

            //  팔: 걷기는 양팔 벌려 균형, 종종걸음은 앞뒤로 휘젓고, 외발자전거는 위아래로 파닥인다.
            float spread = walk ? (round == 0 ? 78f + s * 6f : round == 1 ? 50f : 95f + s * 28f)
                         : dance ? 135f + Mathf.Sin(seconds * 11f) * 25f : 60f;
            spread = Mathf.Lerp(spread, 160f, flinch01);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float swing = walk && round == 1 ? s * 35f * side : 0f;
                arms[i].localRotation = Quaternion.Euler(swing, 0f, side * spread);
                legs[i].localRotation = walk ? Quaternion.Euler(round == 2 ? s * 30f * side : s * 26f * side, 0f, 0f)
                                      : dance ? Quaternion.Euler(0f, 0f, side * (12f + 12f * Mathf.Sin(seconds * 11f)))
                                      : Quaternion.identity;
            }
            if (proud)
            {
                arms[0].localRotation = Quaternion.Euler(0f, 0f, -42f);                                          // 허리에 손
                arms[1].localRotation = Quaternion.Euler(0f, 0f, 150f + Mathf.Sin(seconds * 12f) * 22f);         // 손 흔들기
            }
            if (dance)
            {
                //  한 손에 든 조각을 입으로 가져갔다 뗀다.
                float chew = Mathf.Clamp01(Mathf.Sin(seconds * 7f));
                arms[1].localRotation = Quaternion.Slerp(arms[1].localRotation, Quaternion.Euler(-120f, -45f, 20f), chew);
            }
            if (wheel != null)
            {
                wheel.localRotation = Quaternion.Euler(0f, 0f, walk ? -heading * seconds * 400f : 0f);
            }
            bool sweating = walk && (round == 1 || round == 2 || flinch01 > 0f);
            if (sweat.gameObject.activeSelf != sweating) { sweat.gameObject.SetActive(sweating); }
            sweat.localPosition = new Vector3(0f, 0.4f - Mathf.Repeat(seconds * 1.4f, 0.5f), 0.3f);
        }

        /// <summary>사과가 먹혔다 — 머리 위 사과를 치우고 손에 한 조각을 쥐여 준다.</summary>
        public void TakeApple()
        {
            apple.gameObject.SetActive(false);
            bite.gameObject.SetActive(true);
        }

        public Material Make(Color color)
        {
            var material = LOPToonMaterials.Create(color);
            materials.Add(material);
            return material;
        }

        public void Destroy()
        {
            Remove(Root);
            foreach (var material in materials) { Remove(material); }
            materials.Clear();
        }

        private static Transform Group(string name, Transform parent, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            return go.transform;
        }

        public static Transform Solid(PrimitiveType type, Transform parent, Vector3 at, Vector3 scale, Material material,
                                      Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());   // 그림일 뿐이다 — 판정은 서버가 한다
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        public static void Remove(Object o)
        {
            if (o == null) { return; }
            if (UnityEngine.Application.isPlaying) { Object.Destroy(o); } else { Object.DestroyImmediate(o); }
        }
    }
}
