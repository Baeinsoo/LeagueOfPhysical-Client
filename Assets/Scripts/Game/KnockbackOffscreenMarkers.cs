using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>화면 가장자리 화살표 하나: 뷰포트 자리(0~1, 아래가 0), 가리키는 각(0도 = 오른쪽, 반시계), 색, 거리(m).</summary>
    public readonly struct KnockbackOffscreenMarker
    {
        public readonly Vector2 Viewport;
        public readonly float Degrees;
        public readonly Color Color;
        public readonly float Meters;

        public KnockbackOffscreenMarker(Vector2 viewport, float degrees, Color color, float meters)
        {
            Viewport = viewport;
            Degrees = degrees;
            Color = color;
            Meters = meters;
        }
    }

    /// <summary>
    /// 화면 밖에 있는 다른 선수를 가장자리 화살표로 알린다(브롤스타즈식). 카메라가 따라가는 몸(나, 관전 중이면 보는 사람)은 뺀다.
    /// 계산만 한다 — 그리기는 HUD가 한다.
    /// </summary>
    public class KnockbackOffscreenMarkers
    {
        public const float EdgeMargin = 0.08f;
        private static readonly Color Enemy = new Color(1f, 0.3f, 0.25f);
        private static readonly Color Ally = new Color(0.25f, 0.55f, 1f);

        private readonly ActorRegistry actors;
        private readonly CameraController cameraController;
        private readonly KnockbackClientState state;
        private readonly IGameDataStore gameDataStore;
        private readonly List<KnockbackOffscreenMarker> markers = new List<KnockbackOffscreenMarker>();
        private readonly List<Transform> bodies = new List<Transform>();

        public KnockbackOffscreenMarkers(ActorRegistry actors, CameraController cameraController,
                                         KnockbackClientState state, IGameDataStore gameDataStore)
        {
            this.actors = actors;
            this.cameraController = cameraController;
            this.state = state;
            this.gameDataStore = gameDataStore;
        }

        public IReadOnlyList<KnockbackOffscreenMarker> Current => markers;

        public void Refresh()
        {
            markers.Clear();
            var camera = cameraController != null ? cameraController.MainCamera : null;
            var focus = cameraController != null ? cameraController.Target : null;
            if (camera == null || focus == null)
            {
                return;
            }

            bodies.Clear();
            foreach (var actor in actors.Values)
            {
                if (actor.visualGameObject != null) bodies.Add(actor.visualGameObject.transform);
            }
            if (!FollowsBody(focus, bodies))
            {
                return;   // 피니시 줌 등 빈 물체를 따라가는 중 — 누가 '나'인지 모르니 그리지 않는다
            }

            int myTeam = state.TeamCount >= 2 ? state.MyTeamOf(gameDataStore?.userEntityId, gameDataStore?.formerEntityId) : 0;
            float aspect = camera.pixelHeight > 0 ? camera.pixelWidth / (float)camera.pixelHeight : 16f / 9f;
            foreach (var actor in actors.Values)
            {
                var model = actor.visualGameObject;
                if (model == null || model.transform == focus || state.IsEliminated(actor.entityId)
                    || !KnockbackTeamRingView.ShowsRing(model.transform.position.y))
                {
                    continue;
                }
                var position = model.transform.position;
                if (!TryEdge(camera.WorldToViewportPoint(position), aspect, EdgeMargin, out var edge, out var degrees))
                {
                    continue;
                }
                bool ally = myTeam != 0 && state.TeamOf(actor.entityId) == myTeam;
                var flat = position - focus.position;
                flat.y = 0f;
                markers.Add(new KnockbackOffscreenMarker(edge, degrees, ally ? Ally : Enemy, flat.magnitude));
            }
        }

        /// <summary>카메라가 선수 몸 하나를 따라가고 있는가(나 또는 관전 대상). 아니면 화살표를 내지 않는다.</summary>
        public static bool FollowsBody(Transform focus, IReadOnlyList<Transform> bodies)
        {
            if (focus == null) return false;
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i] == focus) return true;
            }
            return false;
        }

        /// <summary>
        /// 뷰포트 점(z = 카메라 앞 거리)이 화면 밖이면 가장자리(여백 margin 안쪽)의 자리와 가리킬 각을 낸다.
        /// 각은 화면 픽셀 기준이라 화면 비율(가로/세로)이 필요하다.
        /// </summary>
        public static bool TryEdge(Vector3 viewport, float aspect, float margin, out Vector2 edge, out float degrees)
        {
            edge = default;
            degrees = 0f;
            bool behind = viewport.z < 0f;
            if (!behind && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f)
            {
                return false;
            }

            var dir = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f);
            if (behind) dir = -dir;   // 카메라 뒤의 점은 뷰포트 좌표가 뒤집혀 나온다
            if (dir.sqrMagnitude < 1e-8f) dir = Vector2.down;

            float half = 0.5f - margin;
            float tx = Mathf.Abs(dir.x) > 1e-6f ? half / Mathf.Abs(dir.x) : float.MaxValue;
            float ty = Mathf.Abs(dir.y) > 1e-6f ? half / Mathf.Abs(dir.y) : float.MaxValue;
            edge = new Vector2(0.5f, 0.5f) + dir * Mathf.Min(tx, ty);

            degrees = Mathf.Atan2(dir.y, dir.x * aspect) * Mathf.Rad2Deg;
            if (degrees < 0f) degrees += 360f;
            return true;
        }
    }
}
