using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LOP
{
    /// <summary>
    /// 경기 카메라를 화면을 그리는 순간에만 빌려 다른 자세로 찍고, 다 그리면 바로 돌려준다.
    /// 계속 들고 있으면, 그사이 내 몸이 붙어 카메라가 "지금 각도"를 기준으로 삼을 때 빌린 자세를 제 것으로 기억한다.
    /// </summary>
    public sealed class BorrowedCamera : IDisposable
    {
        private readonly Camera camera;
        private Vector3 position, ownPosition;
        private Quaternion rotation, ownRotation;
        private float fieldOfView, ownFieldOfView;
        private bool aimed, borrowed;

        public BorrowedCamera(Camera camera)
        {
            this.camera = camera;
            RenderPipelineManager.beginContextRendering += OnBegin;
            RenderPipelineManager.endContextRendering += OnEnd;
        }

        /// <summary>다음 화면부터 이 자세로 찍는다.</summary>
        public void Aim(Vector3 from, Vector3 at, float fov)
        {
            position = from;
            rotation = Quaternion.LookRotation(at - from);
            fieldOfView = fov;
            aimed = true;
        }

        private void OnBegin(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!aimed || camera == null || !cameras.Contains(camera)) return;
            GiveBack();   // 앞 화면을 그리다 말았으면 먼저 돌려준다
            ownPosition = camera.transform.position;
            ownRotation = camera.transform.rotation;
            ownFieldOfView = camera.fieldOfView;
            borrowed = true;
            camera.transform.SetPositionAndRotation(position, rotation);
            camera.fieldOfView = fieldOfView;
        }

        private void OnEnd(ScriptableRenderContext context, List<Camera> cameras) => GiveBack();

        private void GiveBack()
        {
            if (!borrowed) return;
            borrowed = false;
            if (camera == null) return;
            camera.transform.SetPositionAndRotation(ownPosition, ownRotation);
            camera.fieldOfView = ownFieldOfView;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginContextRendering -= OnBegin;
            RenderPipelineManager.endContextRendering -= OnEnd;
            GiveBack();
        }
    }
}
