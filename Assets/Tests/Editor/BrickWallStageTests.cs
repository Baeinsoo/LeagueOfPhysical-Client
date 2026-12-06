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
        public void 망치_열기는_쇠머리_렌더러_하나에만_칠하고_재질은_공유_자산이다()
        {
            var parent = new GameObject("HammerTest");
            try
            {
                var parts = BrickWallLook.BuildHammer(parent.transform, Color.red, new MaterialPropertyBlock());
                var heated = new Color(0.9f, 0.4f, 0.1f);
                var block = new MaterialPropertyBlock();
                CardRushDraw.Tint(parts.Iron, block, heated, 1f);
                foreach (var r in parts.Root.GetComponentsInChildren<Renderer>())
                {
                    var mpb = new MaterialPropertyBlock();
                    r.GetPropertyBlock(mpb);
                    bool has = !mpb.isEmpty && mpb.GetColor("_BaseColor").r > 0.85f && mpb.GetColor("_BaseColor").g > 0.35f && mpb.GetColor("_BaseColor").g < 0.45f;
                    Assert.AreEqual(r == parts.Iron, has, r.name + " 열기 칠");
                    Assert.IsTrue(r.sharedMaterial == BrickWallModels.Prop || r.sharedMaterial == BrickWallModels.PropTint || r.sharedMaterial == BrickWallModels.PropIron, r.name);
                }
                Assert.AreEqual(ShadowCastingMode.On, parts.Iron.shadowCastingMode);
                Assert.AreEqual("Head", parts.Iron.name);
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        // ---------------------------------------------------------------- 돌·파편

        [Test]
        public void 덩이_크기는_세_단계이고_FBX_덩이는_반지름_1_안이다()
        {
            for (int k = 0; k < BrickWallModels.ChunkVariants; k++)
            {
                foreach (var p in BrickWallModels.Chunk(k).vertices) Assert.LessOrEqual(p.magnitude, 1.0001f, "반지름 1 안 — 단계 반지름을 그대로 곱한다");
            }
            Assert.Less(BrickWallFx.ChunkTiers[0], BrickWallFx.ChunkTiers[1]);
            Assert.Less(BrickWallFx.ChunkTiers[1], BrickWallFx.ChunkTiers[2]);
            var tiers = new HashSet<int>();
            for (int i = 0; i < 7; i++) tiers.Add(BrickWallFx.ChunkTier(i, 7));
            Assert.AreEqual(3, tiers.Count, "내 탑(7개)은 세 단계가 다 나온다");
            Assert.AreEqual(2, BrickWallFx.ChunkTier(0, 4), "큰 덩어리 하나");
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
                var fbxChunks = new HashSet<Mesh>();
                for (int k = 0; k < BrickWallModels.ChunkVariants; k++) fbxChunks.Add(BrickWallModels.Chunk(k));
                var fbxShards = new HashSet<Mesh>();
                for (int k = 0; k < BrickWallModels.ShardVariants; k++) fbxShards.Add(BrickWallModels.Shard(k));
                Assert.AreEqual(7, fx.LiveOf(BrickWallFx.Kind.Chunk), "내 탑은 덩이 7");
                Assert.AreEqual(3, fx.LiveOf(BrickWallFx.Kind.Plate), "내 탑은 판 조각 3");
                Material stone = null;
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Chunk))
                {
                    Assert.IsTrue(fbxChunks.Contains(p.F.sharedMesh), "덩이 메시는 FBX 덩이 중 하나");
                    chunkMeshes.Add(p.F.sharedMesh.name);
                    sizes.Add(p.BaseScale.x);
                    stone = p.R.sharedMaterial;
                    Assert.AreSame(BrickWallModels.Prop, stone, "돌 덩이는 팔레트 재질");
                    Assert.AreEqual(ShadowCastingMode.On, p.R.shadowCastingMode, "덩어리는 그림자를 드리운다");
                }
                Assert.Greater(chunkMeshes.Count, 1, "덩어리 모양이 섞인다");
                sizes.Sort();
                Assert.Greater(sizes[sizes.Count - 1], sizes[0] * 1.8f, "큰 것과 작은 것");
                Assert.Greater(fx.LiveOf(BrickWallFx.Kind.Plate), 0);
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Plate))
                {
                    Assert.IsTrue(fbxShards.Contains(p.F.sharedMesh), "판 조각 메시는 FBX 조각 중 하나");
                    Assert.AreEqual(p.F.sharedMesh.subMeshCount, p.R.sharedMaterials.Length, "서브메시마다 재질");
                    foreach (var m in p.R.sharedMaterials) Assert.AreSame(BrickWallModels.Prop, m, "앞 판색·옆 돌색은 팔레트가 낸다");
                }
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Chunk))
                    Assert.AreEqual(p.F.sharedMesh.subMeshCount, p.R.sharedMaterials.Length, "덩이도 서브메시마다 재질");
            }
            finally
            {
                fx.Dispose();
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void 상자_덩이와_판_조각은_상자_색_재질이다()
        {
            var parent = new GameObject("FxTest");
            var fx = new BrickWallFx(parent.transform);
            try
            {
                fx.Break(Vector3.zero, Quaternion.identity, 0, true, Color.red, true);
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Chunk))
                    foreach (var m in p.R.sharedMaterials) Assert.AreNotSame(BrickWallModels.Prop, m, "상자 덩이는 상자 색");
                foreach (var p in fx.Pieces(BrickWallFx.Kind.Plate))
                    foreach (var m in p.R.sharedMaterials) Assert.AreNotSame(BrickWallModels.Prop, m, "상자 판 조각도 상자 색");
            }
            finally
            {
                fx.Dispose();
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void Fx와_AliveFx를_만들고_지워도_공유_메시와_재질은_살아_있고_얼룩_굽기는_없다()
        {
            int speckles = CountTextures("BrickWall_Speckle") + CountTextures("BrickWall_StoneBumped") + CountTextures("BrickWall_StoneNormal");
            var chunk = BrickWallModels.Chunk(0);
            var shard = BrickWallModels.Shard(0);
            var prop = BrickWallModels.Prop;
            var parent = new GameObject("FxTest");
            var fx = new BrickWallFx(parent.transform);
            var alive = new BrickWallAliveFx(StateWith(2, 0));
            alive.Start();
            try
            {
                fx.Break(Vector3.zero, Quaternion.identity, 0, false, Color.red, true);
                Assert.AreEqual(speckles, CountTextures("BrickWall_Speckle") + CountTextures("BrickWall_StoneBumped") + CountTextures("BrickWall_StoneNormal"),
                    "돌 얼룩·노멀맵을 굽지 않는다");
            }
            finally
            {
                alive.Dispose();
                fx.Dispose();
                Object.DestroyImmediate(parent);
            }
            Assert.IsTrue(chunk != null && shard != null && prop != null, "Dispose가 공유 자산을 지우지 않았다");
            Assert.AreSame(chunk, BrickWallModels.Chunk(0));
            Assert.IsNotNull(chunk.vertices);
            Assert.AreSame(prop, BrickWallModels.Prop);
        }

        private static int CountTextures(string name)
        {
            int n = 0;
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>()) if (t.name == name) n++;
            return n;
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
                if (BrickWallStageLighting.IsHdr(cam))
                {
                    Assert.IsTrue(volume.sharedProfile.TryGet<Bloom>(out var bloom));
                    Assert.AreEqual(BrickWallStageLighting.BloomThresholdHdr, bloom.threshold.value, 1e-5f, "HDR 문턱");
                    Assert.LessOrEqual(bloom.intensity.value, 0.5f, "블룸은 약하게");
                }
                else
                {
                    Assert.IsFalse(volume.sharedProfile.TryGet<Bloom>(out _), "LDR이면 블룸 없음");
                }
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
                Assert.AreEqual(LightShadows.Soft, sun.shadows, "맵 그림자는 건드리지 않는다");
                Assert.IsTrue(data.renderShadows, "카메라 그림자도 그대로");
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
        public void 켠_채면_그림자_끔인_카메라도_그림자를_켜고_해제하면_원래대로()
        {
            var (go, cam, sun) = Rig(LightShadows.Soft, 1f, false);
            var lighting = new BrickWallStageLighting();
            try
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderShadows = false;
                lighting.Apply(cam, sun, true);
                Assert.IsTrue(data.renderShadows, "연출 켬이면 카메라 그림자도 켠다");
                lighting.Dispose();
                Assert.IsFalse(data.renderShadows, "해제하면 원래 값(끔)");
            }
            finally
            {
                lighting.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 끈_채로_켜도_그림자_없는_맵은_없는_채_카메라_그림자_끔도_그대로이고_해제_뒤도_같다()
        {
            var (go, cam, sun) = Rig(LightShadows.None, 0.6f, false);
            var lighting = new BrickWallStageLighting();
            try
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderShadows = false;
                lighting.Apply(cam, sun, false);
                Assert.AreEqual(LightShadows.None, sun.shadows);
                Assert.AreEqual(0.6f, sun.shadowStrength, 1e-5f, "진하기도 그대로");
                Assert.IsFalse(data.renderShadows);
                lighting.Dispose();
                Assert.AreEqual(LightShadows.None, sun.shadows);
                Assert.IsFalse(data.renderShadows);
            }
            finally
            {
                lighting.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HDR_볼륨은_블룸_문턱_1_25와_비네팅을_갖는다()
        {
            var profile = BrickWallStageLighting.BuildProfile(true);
            try
            {
                Assert.IsTrue(profile.TryGet<Bloom>(out var bloom), "HDR: 블룸 있음");
                Assert.AreEqual(1.25f, bloom.threshold.value, 1e-5f);
                Assert.IsTrue(profile.TryGet<Vignette>(out _));
                var ldr = BrickWallStageLighting.BuildProfile(false);
                Assert.IsFalse(ldr.TryGet<Bloom>(out _), "LDR: 블룸 없음");
                Assert.IsTrue(ldr.TryGet<Vignette>(out _));
                Object.DestroyImmediate(ldr);
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void LDR_카메라는_볼륨에_블룸이_없고_비네팅만_있다()
        {
            var (go, cam, sun) = Rig(LightShadows.Soft, 1f, false);
            var lighting = new BrickWallStageLighting();
            try
            {
                cam.allowHDR = false;
                lighting.Apply(cam, sun, true);
                Assert.IsNotNull(lighting.Volume);
                Assert.IsFalse(lighting.Volume.sharedProfile.TryGet<Bloom>(out _), "LDR: 블룸 없음");
                Assert.IsTrue(lighting.Volume.sharedProfile.TryGet<Vignette>(out _), "비네팅은 있다");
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
