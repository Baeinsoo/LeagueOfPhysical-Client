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
        private const float FieldOfView = 36f;

        private readonly IMatchLineupStage stage;
        private readonly IReadOnlyList<LineupPlayer> players;
        private readonly LineupGreetings greetings;
        private readonly Camera camera;
        private readonly float originalFov;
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
            camera = stage.Camera;
            originalFov = camera != null ? camera.fieldOfView : 0f;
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
        public void BuildNext(CosmeticCatalog catalog, AppearanceColorPalette palette)
        {
            if (built >= figures.Length) return;
            var figure = new GameObject("LineupPlayer").AddComponent<LobbyPlayer>();
            figure.transform.SetParent(root.transform, false);
            figure.SmilesAtRest = true;
            figure.Init(catalog, palette);
            figure.Stand(FigurePosition(stage, built, figures.Length), stage.FacingYaw, 1f);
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

        /// <summary>첫 선수의 몸이 붙어 첫 장면을 보여 줘도 되는가.</summary>
        public bool FirstReady => built > 0 && figures[0].HasBody;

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
            if (camera == null) return;
            var yaw = CameraYaw;
            camera.fieldOfView = FieldOfView;
            camera.transform.position = stage.Center + yaw * new Vector3(frame.CameraX + CameraSide, CameraHeight, -CameraDistance);
            camera.transform.LookAt(stage.Center + yaw * new Vector3(frame.CameraX, LookHeight, 0f));
        }

        public void Dispose()
        {
            foreach (var g in greeters) g?.Dispose();
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            hidden.Clear();
            foreach (var (sun, rotation) in suns) if (sun != null) sun.rotation = rotation;
            suns.Clear();
            if (camera != null) camera.fieldOfView = originalFov;
            if (root == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(root);
            else UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
