using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LOP.Tests
{
    /// <summary>벽 허물기 3D 다듬기 — 망치·돌·파편 모양, 관중 실루엣·무대 조명, 이 판 전용 조명·후처리.</summary>
    public class BrickWallStageTests
    {
        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static BrickWallClientState StateWith(int n, int mySeat)
        {
            var state = new BrickWallClientState(new Store());
            var m = new BrickMatch(42, 40);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        // ---------------------------------------------------------------- 망치

        [Test]
        public void 망치_메시는_정점과_법선을_갖고_쇠머리_재질이_따로다()
        {
            var parent = new GameObject("HammerTest");
            var kit = BrickWallLook.HammerKit.Create();
            try
            {
                var parts = BrickWallLook.BuildHammer(parent.transform, kit, Color.red, new MaterialPropertyBlock());
                var filters = parts.Root.GetComponentsInChildren<MeshFilter>();
                Assert.GreaterOrEqual(filters.Length, 8, "자루·혹·감김 띠·고리·통·테 둘·띠·하이라이트");
                foreach (var f in filters)
                {
                    var mesh = f.sharedMesh;
                    Assert.Greater(mesh.vertexCount, 0, f.name);
                    var n = mesh.normals;
                    Assert.AreEqual(mesh.vertexCount, n.Length, f.name + " 정점마다 법선");
                    foreach (var v in n) Assert.AreEqual(1f, v.magnitude, 1e-3f, f.name);
                }
                //  통은 둥근 모서리·가운데 부풂이 있는 돌림 메시(밋밋한 원기둥 아님).
                var barrelMesh = parts.Barrel.GetComponent<MeshFilter>().sharedMesh;
                Assert.Greater(barrelMesh.vertexCount, 200, "모서리를 둥글린 통");
                //  열기는 쇠머리 재질에만 — 다른 어떤 부분과도 재질을 같이 쓰지 않는다.
                foreach (var r in parts.Root.GetComponentsInChildren<Renderer>())
                {
                    if (r == parts.Barrel) continue;
                    Assert.AreNotSame(parts.Barrel.sharedMaterial, r.sharedMaterial, r.name + "가 쇠머리 재질을 같이 쓴다");
                }
                Assert.AreEqual("Barrel", parts.Barrel.name);
                Assert.IsTrue(parts.Barrel.transform.IsChildOf(parts.Head));
                //  머리 전체가 망치 자세 식의 머리 크기 안(맞는 자리 계산이 그대로 맞게).
                foreach (var f in parts.Head.GetComponentsInChildren<MeshFilter>())
                {
                    var l2h = parts.Head.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    foreach (var v in f.sharedMesh.vertices)
                    {
                        var p = l2h.MultiplyPoint3x4(v);
                        Assert.LessOrEqual(Mathf.Abs(p.x), BrickWallHammerPose.HeadHalfLength + 1e-4f, f.name + " 길이");
                        Assert.LessOrEqual(new Vector2(p.y, p.z).magnitude, BrickWallHammerPose.HeadRadius + 1e-4f, f.name + " 반지름");
                    }
                }
                //  손잡이 감김 띠는 내 색, 그림자를 드리운다.
                var block = new MaterialPropertyBlock();
                parts.Scale.Find("Grip").GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.AreEqual(Color.red, block.GetColor("_BaseColor"));
                Assert.AreEqual(ShadowCastingMode.On, parts.Barrel.shadowCastingMode);
                //  나무 결·쇠 결 텍스처가 붙어 있다.
                Assert.IsNotNull(kit.Wood.mainTexture);
                Assert.IsNotNull(kit.Iron.mainTexture);
            }
            finally
            {
                Object.DestroyImmediate(parent);
                kit.Destroy();
            }
        }

        // ---------------------------------------------------------------- 돌·파편

        [Test]
        public void 돌_노멀맵은_단위_법선이고_울퉁불퉁하며_이음매_없이_반복된다()
        {
            var tex = BrickWallLook.StoneNormalMap(64);
            var again = BrickWallLook.StoneNormalMap(64);
            try
            {
                Assert.AreEqual(64, tex.width);
                var px = tex.GetPixels();
                Assert.AreEqual(px, again.GetPixels(), "같은 씨앗이면 같은 그림");
                int bumpy = 0;
                float edge = 0f, inside = 0f;
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        var n = Decode(px[y * 64 + x]);
                        Assert.AreEqual(1f, n.magnitude, 0.03f);
                        Assert.Greater(n.z, 0f, "바깥을 본다");
                        if (n.z < 0.985f) bumpy++;
                    }
                    edge += (Decode(px[y * 64]) - Decode(px[y * 64 + 63])).magnitude;
                    inside += (Decode(px[y * 64 + 31]) - Decode(px[y * 64 + 32])).magnitude;
                }
                Assert.Greater(bumpy, 64 * 64 / 5, "평평하지 않다");
                Assert.Less(edge, inside * 2.5f + 0.5f, "왼쪽 끝과 오른쪽 끝이 이어진다");
            }
            finally
            {
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(again);
            }
        }

        private static Vector3 Decode(Color c) => new Vector3(c.r * 2f - 1f, c.g * 2f - 1f, c.b * 2f - 1f);

        [Test]
        public void 깨진_벽돌은_크기_그대로_모서리_몇_곳이_깎였다()
        {
            var size = new Vector3(BrickWallLayout.BrickW, BrickWallLayout.BrickH, BrickWallLayout.BrickD);
            var a = BrickWallLook.RoundedBoxMesh(size, BrickWallLook.BrickCorner, 3, 17);
            var b = BrickWallLook.RoundedBoxMesh(size, BrickWallLook.BrickCorner, 3, 48);
            try
            {
                a.RecalculateBounds();
                Assert.That(Vector3.Distance(a.bounds.size, size), Is.LessThan(1e-4f), "경계 상자 = 벽돌 크기");
                var v = a.vertices;
                var n = a.normals;
                var inner = size * 0.5f - Vector3.one * BrickWallLook.BrickCorner;
                int chipped = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    Assert.AreEqual(1f, n[i].magnitude, 1e-3f);
                    Assert.Greater(Vector3.Dot(n[i], v[i]), 0f, "법선이 바깥");
                    var c = new Vector3(Mathf.Clamp(v[i].x, -inner.x, inner.x), Mathf.Clamp(v[i].y, -inner.y, inner.y), Mathf.Clamp(v[i].z, -inner.z, inner.z));
                    if ((v[i] - c).magnitude < BrickWallLook.BrickCorner - 0.008f) chipped++;
                }
                Assert.Greater(chipped, 10, "깎인 정점이 있다");
                var t = a.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (face.sqrMagnitude < 1e-12f) continue;
                    Assert.Greater(Vector3.Dot(face, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]), 0f, "삼각형 " + i / 3);
                }
                Assert.AreNotEqual(a.vertices, b.vertices, "씨앗마다 다른 자리가 깨진다");
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [Test]
        public void 파편은_깎인_다면체_몇_종에_크기_세_단계()
        {
            var meshes = new List<Mesh>();
            try
            {
                for (int k = 0; k < BrickWallLook.ChunkVariants; k++)
                {
                    var m = BrickWallLook.ChunkMesh(k);
                    meshes.Add(m);
                    var v = m.vertices;
                    var n = m.normals;
                    var t = m.triangles;
                    Assert.Greater(t.Length / 3, 40);
                    foreach (var p in v) Assert.LessOrEqual(p.magnitude, 1.0001f, "반지름 1 안");
                    int flatCut = 0;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        //  면마다 꺾어 칠한다: 세 정점 법선이 같고 면 방향과 맞다.
                        Assert.AreEqual(n[t[i]], n[t[i + 1]]);
                        Assert.AreEqual(n[t[i]], n[t[i + 2]]);
                        var face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                        Assert.Greater(Vector3.Dot(face, n[t[i]]), 0f);
                        if (Mathf.Max(v[t[i]].magnitude, Mathf.Max(v[t[i + 1]].magnitude, v[t[i + 2]].magnitude)) < 0.8f) flatCut++;
                    }
                    Assert.Greater(flatCut, 0, "잘려 나간 평평한 면이 있다");
                }
                Assert.AreNotEqual(meshes[0].vertices, meshes[1].vertices, "종류마다 모양이 다르다");

                Assert.Less(BrickWallFx.ChunkTiers[0], BrickWallFx.ChunkTiers[1]);
                Assert.Less(BrickWallFx.ChunkTiers[1], BrickWallFx.ChunkTiers[2]);
                var tiers = new HashSet<int>();
                for (int i = 0; i < 7; i++) tiers.Add(BrickWallFx.ChunkTier(i, 7));
                Assert.AreEqual(3, tiers.Count, "내 탑(7개)은 세 단계가 다 나온다");
                Assert.AreEqual(2, BrickWallFx.ChunkTier(0, 4), "큰 덩어리 하나");

                var shard = BrickWallLook.ShardMesh(0);
                meshes.Add(shard);
                shard.RecalculateBounds();
                Assert.AreEqual(1f, shard.bounds.size.z, 1e-4f, "두께 1(크기로 얇게)");
                Assert.LessOrEqual(shard.bounds.extents.x, 0.5f);
            }
            finally
            {
                foreach (var m in meshes) Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void 깨지면_돌_덩어리와_얼굴판_조각은_다른_모양_다른_재질()
        {
            var parent = new GameObject("FxTest");
            var fx = new BrickWallFx(parent.transform);
            try
            {
                fx.Break(Vector3.zero, Quaternion.identity, 0, false, Color.red, true);
                var chunkMeshes = new HashSet<string>();
                var sizes = new List<float>();
                Material stone = null;
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Chunk))
                {
                    chunkMeshes.Add(p.F.sharedMesh.name);
                    sizes.Add(p.BaseScale.x);
                    stone = p.R.sharedMaterial;
                    Assert.AreEqual(ShadowCastingMode.On, p.R.shadowCastingMode, "덩어리는 그림자를 드리운다");
                }
                Assert.Greater(chunkMeshes.Count, 1, "덩어리 모양이 섞인다");
                sizes.Sort();
                Assert.Greater(sizes[sizes.Count - 1], sizes[0] * 1.8f, "큰 것과 작은 것");
                Assert.Greater(fx.LiveOf(BrickWallFx.Kind.Plate), 0);
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Plate))
                {
                    StringAssert.StartsWith("BrickWall_Shard", p.F.sharedMesh.name, "얼굴판 조각은 들쭉날쭉한 판");
                    Assert.AreNotSame(stone, p.R.sharedMaterial, "돌과 다른 재질");
                }
            }
            finally
            {
                fx.Dispose();
                Object.DestroyImmediate(parent);
            }
        }

        // ---------------------------------------------------------------- 관중·무대 조명

        [Test]
        public void 관중은_영역_색으로_칠한_실루엣이고_이웃끼리_박자가_다르며_조명은_건너편에()
        {
            var state = StateWith(4, 0);
            var decor = new BrickWallArenaDecor(state);
            try
            {
                decor.Start();
                decor.Refresh();
                var root = decor.Root.transform;
                int checkedGroups = 0;
                for (int g = 0; g < root.childCount; g++)
                {
                    var group = root.GetChild(g);
                    if (!group.name.StartsWith("Crowd")) continue;
                    checkedGroups++;
                    var b0 = group.Find("Beat0");
                    var b1 = group.Find("Beat1");
                    Assert.IsNotNull(b0, group.name);
                    Assert.IsNotNull(b1, group.name);
                    Assert.AreNotEqual(b0.localPosition.y, b1.localPosition.y, group.name + " 두 패가 다른 박자");
                    var mesh = b0.GetComponentInChildren<MeshFilter>().sharedMesh;
                    var codes = new HashSet<int>();
                    foreach (var c in mesh.colors) codes.Add(Mathf.RoundToInt(c.r * 5f));
                    Assert.GreaterOrEqual(codes.Count, 4, group.name + " 옷·팔·피부·머리카락(+응원봉·플래카드)");
                    var mat = b0.GetComponentInChildren<Renderer>().sharedMaterial;
                    Assert.AreEqual(1f, mat.GetFloat("_UseRegions"), "영역 색을 쓴다");
                }
                Assert.AreEqual(decor.GroupCount, checkedGroups);
                Assert.Greater(decor.CrowdCount, 100);

                //  무대 조명: 네 개, 기둥·등·렌즈와 빛 웅덩이 가운데는 모두 건너편 반쪽(뿌리 안 +z가 내 자리 쪽).
                Assert.AreEqual(4, decor.LampCount);
                int fixtures = 0;
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (!r.name.StartsWith("Lamp")) continue;
                    var local = root.InverseTransformPoint(r.transform.position);
                    Assert.Less(local.z, 0f, r.name + " 가 카메라 쪽 반에 있다");
                    if (r.name != "LampBeam" && r.name != "LampPool")
                    {
                        Assert.Greater(Mathf.Abs(Mathf.Atan2(local.x, local.z)), Mathf.PI * 0.6f, r.name);
                        fixtures++;
                    }
                }
                Assert.AreEqual(12, fixtures, "등마다 기둥·등갓·렌즈");
            }
            finally
            {
                decor.Dispose();
            }
        }

        // ---------------------------------------------------------------- 이 판 전용 조명·후처리

        private static (GameObject go, Camera cam, Light sun) Rig(LightShadows shadows, float strength, bool post, int mask = 1, bool camData = true)
        {
            var go = new GameObject("StageRig");
            var cam = go.AddComponent<Camera>();
            if (camData)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = post;
                data.renderShadows = true;
                data.volumeLayerMask = mask;
            }
            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(go.transform);
            var sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = shadows;
            sun.shadowStrength = strength;
            return (go, cam, sun);
        }

        private static int StageVolumes()
        {
            int n = 0;
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (v.name == "BrickWallStageVolume") n++;
            return n;
        }

        //  코드로 만든 볼륨 프로파일(장면 밖 객체라 볼륨 개수로는 안 보인다).
        private static int StageProfiles()
        {
            int n = 0;
            foreach (var p in Resources.FindObjectsOfTypeAll<VolumeProfile>())
                if (p != null && p.name == "BrickWallStage") n++;
            return n;
        }

        [Test]
        public void 이_판_조명은_그림자_블룸_비네팅을_켜고_스코프가_사라지면_처음대로()
        {
            var (go, cam, sun) = Rig(LightShadows.None, 0.6f, false);
            var lighting = new BrickWallStageLighting();
            try
            {
                Assert.AreEqual(0, StageVolumes());
                Assert.AreEqual(0, StageProfiles());
                lighting.Apply(cam, sun, true);
                var data = cam.GetUniversalAdditionalCameraData();
                Assert.AreEqual(1 << BrickWallStageLighting.VolumeLayer, data.volumeLayerMask.value, "후처리가 꺼져 있던 카메라는 이 판 볼륨 층만 본다");
                Assert.AreEqual(BrickWallStageLighting.VolumeLayer, lighting.Volume.gameObject.layer);
                Assert.AreEqual(1, StageProfiles());
                Assert.AreNotEqual(LightShadows.None, sun.shadows, "해 그림자를 켠다");
                Assert.AreEqual(BrickWallStageLighting.ShadowStrength, sun.shadowStrength, 1e-5f);
                Assert.IsTrue(data.renderPostProcessing, "카메라 후처리를 켠다");
                Assert.IsTrue(data.renderShadows);
                Assert.AreEqual(1, StageVolumes());
                var volume = lighting.Volume;
                Assert.IsTrue(volume.isGlobal);
                Assert.IsTrue(volume.sharedProfile.TryGet<Bloom>(out var bloom));
                Assert.AreEqual(BrickWallStageLighting.BloomThresholdFor(BrickWallStageLighting.IsHdr(cam)), bloom.threshold.value, 1e-5f, "HDR 여부에 맞는 문턱");
                Assert.LessOrEqual(bloom.intensity.value, 0.5f, "블룸은 약하게");
                Assert.IsTrue(volume.sharedProfile.TryGet<Vignette>(out var vignette));
                Assert.LessOrEqual(vignette.intensity.value, 0.25f, "비네팅은 약하게");

                lighting.Dispose();
                Assert.AreEqual(LightShadows.None, sun.shadows, "해 그림자 되돌림");
                Assert.AreEqual(0.6f, sun.shadowStrength, 1e-5f);
                Assert.IsFalse(data.renderPostProcessing, "카메라 후처리 되돌림");
                Assert.IsTrue(data.renderShadows);
                Assert.AreEqual(1, data.volumeLayerMask.value, "볼륨 마스크 되돌림");
                Assert.AreEqual(0, StageVolumes(), "볼륨이 남지 않는다");
                Assert.AreEqual(0, StageProfiles(), "프로파일이 남지 않는다");
                Assert.IsNull(lighting.Volume);
            }
            finally
            {
                lighting.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 끄는_스위치가_꺼지면_볼륨도_그림자도_없고_해제하면_처음대로()
        {
            var (go, cam, sun) = Rig(LightShadows.Soft, 1f, false);
            var lighting = new BrickWallStageLighting();
            try
            {
                lighting.Apply(cam, sun, false);
                var data = cam.GetUniversalAdditionalCameraData();
                Assert.AreEqual(LightShadows.None, sun.shadows, "그림자 없음");
                Assert.IsFalse(data.renderShadows);
                Assert.IsFalse(data.renderPostProcessing, "후처리를 켜지 않는다");
                Assert.IsNull(lighting.Volume);
                Assert.AreEqual(0, StageVolumes(), "볼륨 없음");
                Assert.AreEqual(0, StageProfiles(), "프로파일 없음");
                Assert.AreEqual(1, data.volumeLayerMask.value, "마스크도 그대로");
                lighting.Dispose();
                Assert.AreEqual(LightShadows.Soft, sun.shadows, "원래 그림자로");
                Assert.IsTrue(data.renderShadows);
            }
            finally
            {
                lighting.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 블룸_문턱은_HDR이면_1보다_높고_HDR이_아니면_거의_흰색만_넘는다()
        {
            Assert.Greater(BrickWallStageLighting.BloomThresholdFor(true), 1.1f, "HDR: 1 이하 보통 그림(얼굴판 글자)은 안 번진다");
            float ldr = BrickWallStageLighting.BloomThresholdFor(false);
            Assert.Less(ldr, 1f, "HDR이 아니면 색이 1에서 잘린다 — 1보다 낮아야 켜진다");
            Assert.GreaterOrEqual(ldr, 0.95f, "거의 흰색만");
        }

        [Test]
        public void 후처리가_이미_켜진_카메라는_원래_보던_볼륨에_이_판_볼륨만_더하고_해제하면_되돌린다()
        {
            int mask = 1 | (1 << 4);
            var (go, cam, sun) = Rig(LightShadows.Soft, 1f, true, mask);
            var lighting = new BrickWallStageLighting();
            try
            {
                lighting.Apply(cam, sun, true);
                var data = cam.GetUniversalAdditionalCameraData();
                Assert.AreEqual(mask | (1 << BrickWallStageLighting.VolumeLayer), data.volumeLayerMask.value);
                Assert.IsTrue(data.renderPostProcessing);
                lighting.Dispose();
                Assert.AreEqual(mask, data.volumeLayerMask.value, "마스크 되돌림");
                Assert.IsTrue(data.renderPostProcessing, "원래 켜져 있었으니 그대로");
            }
            finally
            {
                lighting.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 카메라_부가_정보를_새로_붙였으면_해제할_때_뗀다()
        {
            var (go, cam, sun) = Rig(LightShadows.Soft, 1f, false, 1, camData: false);
            var lighting = new BrickWallStageLighting();
            try
            {
                Assert.IsFalse(cam.TryGetComponent<UniversalAdditionalCameraData>(out _));
                lighting.Apply(cam, sun, true);
                Assert.IsTrue(cam.TryGetComponent<UniversalAdditionalCameraData>(out _), "양성: 켤 때 붙었다");
                lighting.Dispose();
                Assert.IsFalse(cam.TryGetComponent<UniversalAdditionalCameraData>(out _), "우리가 붙인 것은 뗀다");
            }
            finally
            {
                lighting.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 카메라를_못_찾으면_해도_안_바꾸고_해제_뒤의_다시_찾기는_아무것도_켜지_않는다()
        {
            bool had = PlayerPrefs.HasKey(BrickWallStageLighting.HighFxKey);
            int was = PlayerPrefs.GetInt(BrickWallStageLighting.HighFxKey, 1);
            var (go, cam, sun) = Rig(LightShadows.None, 0.6f, false);
            var lighting = new BrickWallStageLighting();
            bool cameraReady = false;
            lighting.CameraSource = () => cameraReady ? cam : null;
            lighting.SunSource = () => sun;
            try
            {
                BrickWallStageLighting.HighFx = true;
                var data = cam.GetUniversalAdditionalCameraData();
                lighting.Start();
                Assert.AreEqual(LightShadows.None, sun.shadows, "카메라가 없으면 해 그림자도 켜지 않는다(반쯤 켜짐 없음)");
                Assert.AreEqual(0, StageVolumes());
                lighting.RetryFind();
                Assert.AreEqual(LightShadows.None, sun.shadows);

                //  양성 대조: 카메라가 생기면 다시 찾기가 켠다.
                cameraReady = true;
                lighting.RetryFind();
                Assert.AreNotEqual(LightShadows.None, sun.shadows, "양성: 카메라가 생기자 켰다");
                Assert.AreEqual(1, StageVolumes());
                lighting.Dispose();
                Assert.AreEqual(LightShadows.None, sun.shadows);

                //  해제한 뒤 같은 프레임에 예약돼 있던 다시 찾기가 돌아도 아무것도 켜지 않는다.
                var late = new BrickWallStageLighting();
                cameraReady = false;
                late.CameraSource = () => cameraReady ? cam : null;
                late.SunSource = () => sun;
                late.Start();
                late.Dispose();
                cameraReady = true;
                late.RetryFind();
                Assert.AreEqual(LightShadows.None, sun.shadows, "해제 뒤 다시 켜지 않는다");
                Assert.IsFalse(data.renderPostProcessing, "해제 뒤 후처리 안 켠다");
                Assert.AreEqual(0, StageVolumes(), "해제 뒤 볼륨 없음");
                Assert.AreEqual(0, StageProfiles(), "해제 뒤 프로파일 없음");
                late.Apply(cam, sun, true);
                Assert.AreEqual(0, StageVolumes(), "해제 뒤 직접 켜기도 무시");
            }
            finally
            {
                lighting.Dispose();
                foreach (var d in Object.FindObjectsByType<KnockbackLateUpdateDriver>(FindObjectsSortMode.None))
                    if (d.name == "BrickWallStageLightingDriver") Object.DestroyImmediate(d.gameObject);
                if (had) PlayerPrefs.SetInt(BrickWallStageLighting.HighFxKey, was);
                else PlayerPrefs.DeleteKey(BrickWallStageLighting.HighFxKey);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 끄는_스위치는_PlayerPrefs_키_하나이고_없으면_켜짐()
        {
            bool had = PlayerPrefs.HasKey(BrickWallStageLighting.HighFxKey);
            int was = PlayerPrefs.GetInt(BrickWallStageLighting.HighFxKey, 1);
            try
            {
                Assert.AreEqual("LOP.BrickWall.HighFx", BrickWallStageLighting.HighFxKey);
                PlayerPrefs.DeleteKey(BrickWallStageLighting.HighFxKey);
                Assert.IsTrue(BrickWallStageLighting.HighFx, "기본 켜짐");
                BrickWallStageLighting.HighFx = false;
                Assert.AreEqual(0, PlayerPrefs.GetInt(BrickWallStageLighting.HighFxKey, 1));
                Assert.IsFalse(BrickWallStageLighting.HighFx);
            }
            finally
            {
                if (had) PlayerPrefs.SetInt(BrickWallStageLighting.HighFxKey, was);
                else PlayerPrefs.DeleteKey(BrickWallStageLighting.HighFxKey);
            }
        }

        [Test]
        public void 이_판_조명은_벽_허물기_맵에만_등록된다()
        {
            //  맵 23(원판)과 다른 모드는 조명·후처리를 건드리지 않는다 — 등록 자리가 벽 허물기 구성뿐이어야 한다.
            var configure = typeof(TriGrabLifetimeScope).GetMethod("ConfigureBrickWall", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var ring = typeof(TriGrabLifetimeScope).GetMethod("ConfigureRing", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(configure);
            Assert.IsNotNull(ring);
            var builder = new VContainer.ContainerBuilder();
            var scopeGo = new GameObject("ScopeTest");
            scopeGo.SetActive(false);
            try
            {
                var scope = scopeGo.AddComponent<TriGrabLifetimeScope>();
                configure.Invoke(scope, new object[] { builder });
                Assert.IsTrue(builder.Exists(typeof(BrickWallStageLighting)), "벽 허물기에 등록");
                var ringBuilder = new VContainer.ContainerBuilder();
                ring.Invoke(scope, new object[] { ringBuilder });
                Assert.IsFalse(ringBuilder.Exists(typeof(BrickWallStageLighting)), "원판에는 없다");
            }
            finally
            {
                Object.DestroyImmediate(scopeGo);
            }
        }
    }
}
