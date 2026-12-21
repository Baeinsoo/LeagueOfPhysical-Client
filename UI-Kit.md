# UI Toolkit 버튼과 진행 바

화면에 Assets/UI/Kit/Kit.uss를 연결한다. 로비 USS는 필요 없다.
아래 예시의 크기는 패널 단위이며 실제 화면에서는 배치용 USS로 조절한다.

```xml
<ui:UXML xmlns:ui="UnityEngine.UIElements" xmlns:lop="LOP.UI">
    <ui:VisualElement class="kit">
        <ui:Button name="confirm" class="kit-press kit-play kit-action">
            <lop:KitPlate class="kit-slant kit-action__face" />
            <ui:Label text="확인" class="kit-action__label" />
        </ui:Button>
        <ui:VisualElement name="tabs" class="kit-switch" style="width:480px; height:143px;">
            <lop:KitPlate class="kit-slant kit-switch__base" />
            <ui:VisualElement class="kit-switch__track" picking-mode="Ignore">
                <lop:KitPlate class="kit-switch__slider" />
            </ui:VisualElement>
            <ui:Button name="owned" text="보유" class="kit-press kit-switch__option kit-switch__first" />
            <ui:Button name="all" text="전체" class="kit-press kit-switch__option kit-switch__second" />
        </ui:VisualElement>
        <ui:VisualElement class="kit-meter" style="width:320px;">
            <ui:VisualElement name="fill" class="kit-meter__fill" />
        </ui:VisualElement>
    </ui:VisualElement>
</ui:UXML>
```

```cs
var tabs = root.Q("tabs");
tabs.Q<Button>("owned").clicked += () => tabs.RemoveFromClassList("kit-switch--second");
tabs.Q<Button>("all").clicked += () => tabs.AddToClassList("kit-switch--second");
KitProgress.SetRatio(root.Q("fill"), 0.6f);
```

- 실제 선택 상태가 있으면 클릭 시 상태를 변경하고, 상태를 구독하는 곳에서만 EnableInClassList로 표시를 갱신한다.
- 버튼에 kit-action--red를 추가하면 빨간색이 된다. 상위 요소의 ranked는 토글과 버튼을 함께 전환한다. 독립적으로 동작할 토글은 ranked 바깥에 둔다.
- 진행 바 바깥에 kit-meter--gold를 추가하면 금색으로 변하고 폭이 0.32초 동안 전환된다.
- 카드에는 KitPlate에 kit-slant와 kit-slant--navy 또는 kit-slant--art를 함께 지정한다. 그림은 SetArt(Texture2D)로 넣는다.
- KitPlate는 터치를 통과시킨다. 너비 70 이하 또는 깊이를 뺀 높이 48 이하에서는 그리지 않는다.
