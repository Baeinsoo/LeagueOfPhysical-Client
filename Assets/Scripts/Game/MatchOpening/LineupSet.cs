using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 소개 동안의 3D 화면 — 나란히 선 소개용 선수, 그 앞을 지나는 카메라, 옆에서 비추는 해, 숨긴 실제 선수들.
    /// <see cref="Dispose"/>가 모두 원래대로 돌린다.
    /// </summary>
    public sealed class LineupSet : IDisposable
    {
        private const float CameraHeight = 0.98f;
        private const float CameraDistance = 2.5f;
        private const float CameraSide = -0.25f;
        private const float LookHeight = 0.88f;
        private const float LegHeight = 0.2f;
        private const float FieldOfView = 36f;

        //  화면이 이보다 좁으면(태블릿) 두 사람이 옆으로 잘린다.
        private const float NarrowestAspect = 1.7f;

        /// <summary>좁은 화면에서 옆이 잘리지 않게 넓혀 보는 배율. 보통 폰은 1.</summary>
        public static float Widen(float aspect) => aspect > 0f ? Mathf.Max(1f, NarrowestAspect / aspect) : 1f;

        /// <summary>그 화면 비율에서의 세로 화각(도).</summary>
        public static float FieldOfViewFor(float aspect)
            => 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad) * Widen(aspect));

        /// <summary>
        /// 쌍의 가운데에서 옆으로 x(m)만큼 떨어진 선수의 다리가 화면 가운데에서 얼마나 옆에 보이나 — 화면 높이에 대한 비율.
        /// </summary>
        public static float FeetOnScreen(float x, float aspect)
        {
            var from = new Vector3(LineupTimeline.RestingCameraX + CameraSide, CameraHeight, -CameraDistance);
            var look = Quaternion.LookRotation(new Vector3(LineupTimeline.RestingCameraX, LookHeight, 0f) - from);
            var seen = Quaternion.Inverse(look) * (new Vector3(x, LegHeight, 0f) - from);
            return seen.x / seen.z / (2f * Mathf.Tan(FieldOfViewFor(aspect) * 0.5f * Mathf.Deg2Rad));
        }

        private readonly IMatchLineupStage stage;
        private readonly IReadOnlyList<LineupPlayer> players;
        private readonly LineupGreetings greetings;
        private readonly BorrowedCamera camera;
        private readonly GameObject root;
        private readonly LobbyPlayer[] figures;
        private readonly LineupGreetingPlayer[] greeters;
        private readonly List<(Transform sun, Quaternion rotation)> suns = new List<(Transform, Quaternion)>();
        private readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
        private readonly List<Renderer> scratch = new List<Renderer>();
        private int built;

        public LineupSet(IMatchLineupStage stage, IReadOnlyList<LineupPlayer> players, LineupGreetings greetings)
        {
            this.stage = stage;
            this.players = players;
            this.greetings = greetings;
            camera = new BorrowedCamera(stage.Camera);
            root = new GameObject("MatchLineup");
            figures = new LobbyPlayer[players.Count];
            greeters = new LineupGreetingPlayer[players.Count];
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type != LightType.Directional) continue;
                suns.Add((light.transform, light.transform.rotation));
                light.transform.rotation = Quaternion.Euler(stage.SunAngles);
            }
        }

        /// <summary>선수들이 마주 보는 카메라가 보는 방향.</summary>
        private Quaternion CameraYaw => Quaternion.Euler(0f, stage.FacingYaw + 180f, 0f);

        public static Vector3 FigurePosition(IMatchLineupStage stage, int index, int count)
            => stage.Center + Quaternion.Euler(0f, stage.FacingYaw + 180f, 0f) * new Vector3(LineupTimeline.PlayerX(index, count), 0f, 0f);

        /// <summary>한 프레임에 한 명씩 세운다 — 여덟 명을 한꺼번에 만들면 첫 화면이 멈칫한다.</summary>
        public void BuildNext(CosmeticCatalog catalog, AppearanceCatalog appearanceCatalog)
        {
            if (built >= figures.Length) return;
            var figure = new GameObject("LineupPlayer").AddComponent<LobbyPlayer>();
            figure.transform.SetParent(root.transform, false);
            figure.SmilesAtRest = true;
            figure.Init(catalog, appearanceCatalog);
            figure.Stand(FigurePosition(stage, built, figures.Length), stage.FacingYaw + LineupTimeline.PlayerTurn(built, figures.Length), 1f);
            figure.SetLook(players[built].Look);
            figures[built++] = figure;
        }

        /// <summary>실제 선수의 몸을 안 그린다. 옷과 소품이 늦게 붙을 수 있어 매 프레임 부른다.</summary>
        public void Hide(GameObject body)
        {
            if (body == null) return;
            body.GetComponentsInChildren(true, scratch);
            foreach (var r in scratch)
            {
                if (r.forceRenderingOff) continue;
                r.forceRenderingOff = true;
                hidden.Add(r);
            }
        }

        /// <summary>경기 카메라에 붙어 다니는 물건(1인칭 활과 손)도 안 그린다 — 카메라를 빌리면 함께 따라온다.</summary>
        public void HideHeldByCamera()
        {
            if (stage.Camera != null) Hide(stage.Camera.gameObject);
        }

        /// <summary>첫 쌍의 몸이 붙어 첫 장면을 보여 줘도 되는가.</summary>
        public bool FirstReady
        {
            get
            {
                int first = Mathf.Min(2, figures.Length);
                if (first == 0 || built < first) return false;
                for (int i = 0; i < first; i++) if (!figures[i].HasBody) return false;
                return true;
            }
        }

        public void Pose(double secondsIn)
        {
            var frame = LineupTimeline.At(secondsIn, figures.Length);
            for (int i = 0; i < built; i++)
            {
                if (greeters[i] == null && figures[i].HasBody)
                {
                    greeters[i] = LineupGreetingPlayer.TryCreate(figures[i].Visual, greetings != null ? greetings.For(players[i], i) : null);
                }
                greeters[i]?.Sample(LineupTimeline.SecondsInTurn(secondsIn, i));
            }
            var yaw = CameraYaw;
            camera.Aim(stage.Center + yaw * new Vector3(frame.CameraX + CameraSide, CameraHeight, -CameraDistance),
                       stage.Center + yaw * new Vector3(frame.CameraX, LookHeight, 0f), FieldOfViewFor(stage.Camera != null ? stage.Camera.aspect : 0f));
        }

        public void Dispose()
        {
            foreach (var g in greeters) g?.Dispose();
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            hidden.Clear();
            foreach (var (sun, rotation) in suns) if (sun != null) sun.rotation = rotation;
            suns.Clear();
            camera.Dispose();
            if (root == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(root);
            else UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
