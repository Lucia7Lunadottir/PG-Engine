"""Холсты Unity (UGUI и TextMeshPro) -> наш холст. RectTransform у нас устроен так же, как у Unity: якоря, Pivot, sizeDelta."""
import math
import re
from pathlib import Path

from PyQt6.QtGui import QColor

from .unity_graph import ref
from .unity_parts import Part
from .unity_yaml import link, number, vector

ALIGN = ["UpperLeft", "UpperCenter", "UpperRight", "MiddleLeft", "MiddleCenter", "MiddleRight", "LowerLeft", "LowerCenter", "LowerRight"]
WHOLE_SPRITE = "21300000"                       # картинка-спрайт целиком; иные номера — кусок атласа
BUILT_IN = "0000000000000000f000000000000000"   # встроенные картинки Unity (UISprite, Background, Knob…)
# встроенная картинка -> скругление углов у нас или своя нарисованная картинка
ROUNDED = {"10905": 4.0, "10907": 4.0, "10917": 3.0, "10901": 0.0, "10911": 9999.0}
DRAWN = {"10913": "Checkmark", "10915": "DropdownArrow"}


def rgba(value):
    r, g, b, a = vector(value, "rgba", 1.0)
    return QColor.fromRgbF(*(min(max(c, 0.0), 1.0) for c in (r, g, b))).name(), min(max(a, 0.0), 1.0)


def rect(data):
    """RectTransform Unity -> наш, поле в поле."""
    q = vector(data.get("m_LocalRotation"), "xyzw")
    angle = math.degrees(2 * math.atan2(q[2], q[3])) if any(q) else 0.0
    return {"Position": vector(data.get("m_AnchoredPosition"), "xy"), "Size": vector(data.get("m_SizeDelta"), "xy"),
            "AnchorMin": vector(data.get("m_AnchorMin"), "xy", .5), "AnchorMax": vector(data.get("m_AnchorMax"), "xy", .5),
            "Pivot": vector(data.get("m_Pivot"), "xy", .5), "Rotation": round(angle, 4), "Scale": vector(data.get("m_LocalScale"), "xy", 1.0)}


def _events(ctx, value):
    """UnityEvent (m_OnClick и др.) -> наш список вызовов. Метод её скрипта — «Класс.Метод»."""
    calls = (((value or {}).get("m_PersistentCalls") or {}).get("m_Calls") or []) if isinstance(value, dict) else []
    result = []
    for call in calls:
        if not isinstance(call, dict) or not call.get("m_MethodName"):
            continue
        kind = str(call.get("m_TargetAssemblyTypeName") or "").split(",")[0].split(".")[-1] or "Object"
        args = call.get("m_Arguments") if isinstance(call.get("m_Arguments"), dict) else {}
        mode = number(call.get("m_Mode"), 1)
        argument = {2: args.get("m_ObjectArgument"), 3: number(args.get("m_IntArgument")), 4: number(args.get("m_FloatArgument")),
                    5: args.get("m_StringArgument"), 6: number(args.get("m_BoolArgument")) > .5}.get(int(mode))
        result.append({"object": ctx.id_of(ref(call.get("m_Target"))) or "", "call": f"{kind}.{call['m_MethodName']}", "value": argument if not isinstance(argument, dict) else None})
    return result


class CanvasPart(Part):
    kinds = ("223",)

    def put(self, ctx, parts, data):
        scaler = ctx.script("CanvasScaler") or {}
        parts["Canvas"] = {"Reference": vector(scaler.get("m_ReferenceResolution"), "xy", 1080.0) if scaler else [1920.0, 1080.0],
                           "Match": number(scaler.get("m_MatchWidthOrHeight"), .5), "Order": int(number(data.get("m_SortingOrder")))}
        if number(data.get("m_RenderMode")) == 2:
            ctx.lose("Canvas в мире (World Space): пока как экранный")


class GroupPart(Part):
    kinds = ("225",)

    def put(self, ctx, parts, data):
        parts["CanvasGroup"] = {"Alpha": number(data.get("m_Alpha"), 1), "Interactable": number(data.get("m_Interactable"), 1) > .5,
                                "BlocksClicks": number(data.get("m_BlocksRaycasts"), 1) > .5}


class ImagePart(Part):
    scripts = ("Image", "RawImage")
    TYPES = {0: "Simple", 1: "Sliced", 2: "Sliced", 3: "Filled"}

    def put(self, ctx, parts, data):
        color, alpha = rgba(data.get("m_Color"))
        file_id, guid = link(data.get("m_Sprite") or data.get("m_Texture"))
        kind = self.TYPES.get(int(number(data.get("m_Type"))), "Simple")
        radius = 0.0
        sprite = ""
        if guid == BUILT_IN:
            radius = ROUNDED.get(file_id, 0.0)
            sprite = ctx.drawn(DRAWN[file_id]) if file_id in DRAWN else ""
            kind = "Simple" if file_id not in DRAWN else kind
        else:
            if guid and file_id != WHOLE_SPRITE and "m_Sprite" in data:
                ctx.lose("Image: кусок атласа — пока картинка целиком")
            sprite = ctx.bring(guid)
        origin = int(number(data.get("m_FillOrigin")))
        vertical = int(number(data.get("m_FillMethod"))) == 1
        parts["Image"] = {"Sprite": sprite, "Color": color, "Alpha": alpha, "Type": kind, "Border": ctx.border(guid) if guid != BUILT_IN else 0.0, "Radius": radius,
                          "FillAmount": number(data.get("m_FillAmount"), 1), "FillFrom": (["Bottom", "Top"] if vertical else ["Left", "Right"])[min(origin, 1)],
                          "PreserveAspect": number(data.get("m_PreserveAspect")) > .5, "BlocksClicks": number(data.get("m_RaycastTarget"), 1) > .5}


class TextPart(Part):
    """TextMeshPro и старый Text Unity."""
    scripts = ("TextMeshProUGUI", "Text")
    ACROSS = {1: "Left", 2: "Center", 4: "Right", 8: "Left", 16: "Center", 32: "Center"}
    DOWN = {256: "Top", 512: "Middle", 1024: "Bottom", 2048: "Middle", 4096: "Middle", 8192: "Middle"}

    def put(self, ctx, parts, data):
        if "m_FontData" in data:                    # старый Text
            font = data["m_FontData"] if isinstance(data["m_FontData"], dict) else {}
            align = int(number(font.get("m_Alignment")))
            color, alpha = rgba(data.get("m_Color"))
            parts["Text"] = {"Value": str(data.get("m_Text") or ""), "Font": ctx.bring(link(font.get("m_Font"))[1]), "FontSize": number(font.get("m_FontSize"), 14),
                             "Color": color, "Alpha": alpha, "Align": ["Left", "Center", "Right"][align % 3], "Vertical": ["Top", "Middle", "Bottom"][align // 3 % 3]}
            return
        color, alpha = rgba(data.get("m_fontColor"))
        style = int(number(data.get("m_fontStyle")))
        across = int(number(data.get("m_HorizontalAlignment"), 1))
        down = int(number(data.get("m_VerticalAlignment"), 256))
        wrap = number(data.get("m_TextWrappingMode", data.get("m_enableWordWrapping")), 1) > .5
        parts["Text"] = {"Value": str(data.get("m_text") or ""), "Font": ctx.font(link(data.get("m_fontAsset"))[1]), "FontSize": number(data.get("m_fontSize"), 36),
                         "Color": color, "Alpha": alpha, "Align": self.ACROSS.get(across, "Left"), "Vertical": self.DOWN.get(down, "Top"),
                         "Bold": bool(style & 1), "Italic": bool(style & 2), "Wrap": wrap, "BestFit": number(data.get("m_enableAutoSizing")) > .5,
                         "Spacing": number(data.get("m_characterSpacing")), "LineHeight": 1.2 + number(data.get("m_lineSpacing")) / 100}


class ButtonPart(Part):
    scripts = ("Button",)

    def put(self, ctx, parts, data):
        colors = data.get("m_Colors") if isinstance(data.get("m_Colors"), dict) else {}
        parts["Button"] = {"Interactable": number(data.get("m_Interactable"), 1) > .5, "HoverColor": rgba(colors.get("m_HighlightedColor"))[0],
                           "PressedColor": rgba(colors.get("m_PressedColor"))[0], "DisabledColor": rgba(colors.get("m_DisabledColor"))[0],
                           "FadeTime": number(colors.get("m_FadeDuration"), .1), "OnClick": _events(ctx, data.get("m_OnClick"))}


class TogglePart(Part):
    scripts = ("Toggle",)

    def put(self, ctx, parts, data):
        parts["Toggle"] = {"IsOn": number(data.get("m_IsOn"), 1) > .5, "Interactable": number(data.get("m_Interactable"), 1) > .5,
                           "Mark": ctx.id_of(ref(data.get("graphic"))) or "", "OnChange": _events(ctx, data.get("onValueChanged"))}


class SliderPart(Part):
    scripts = ("Slider",)

    def put(self, ctx, parts, data):
        parts["Slider"] = {"Value": number(data.get("m_Value")), "Min": number(data.get("m_MinValue")), "Max": number(data.get("m_MaxValue"), 1),
                           "Whole": number(data.get("m_WholeNumbers")) > .5, "Interactable": number(data.get("m_Interactable"), 1) > .5,
                           "Fill": ctx.id_of(ref(data.get("m_FillRect"))) or "", "Handle": ctx.id_of(ref(data.get("m_HandleRect"))) or "",
                           "OnChange": _events(ctx, data.get("m_OnValueChanged"))}


class LayoutPart(Part):
    """Ряд или столбец: поля одинаковые, имя компонента своё."""
    component = ""

    def put(self, ctx, parts, data):
        pad = data.get("m_Padding") if isinstance(data.get("m_Padding"), dict) else {}
        parts[self.component] = {"Left": number(pad.get("m_Left")), "Right": number(pad.get("m_Right")), "Top": number(pad.get("m_Top")), "Bottom": number(pad.get("m_Bottom")),
                       "Spacing": number(data.get("m_Spacing")), "Align": ALIGN[min(int(number(data.get("m_ChildAlignment"))), 8)],
                       "ControlWidth": number(data.get("m_ChildControlWidth")) > .5, "ControlHeight": number(data.get("m_ChildControlHeight")) > .5,
                       "ExpandWidth": number(data.get("m_ChildForceExpandWidth"), 1) > .5, "ExpandHeight": number(data.get("m_ChildForceExpandHeight"), 1) > .5,
                       "Reverse": number(data.get("m_ReverseArrangement")) > .5}


class RowPart(LayoutPart):
    scripts = ("HorizontalLayoutGroup",)
    component = "HorizontalLayoutGroup"


class ColumnPart(LayoutPart):
    scripts = ("VerticalLayoutGroup",)
    component = "VerticalLayoutGroup"


class ElementPart(Part):
    scripts = ("LayoutElement",)

    def put(self, ctx, parts, data):
        parts["LayoutElement"] = {"PreferredWidth": number(data.get("m_PreferredWidth"), -1), "PreferredHeight": number(data.get("m_PreferredHeight"), -1),
                                  "FlexibleWidth": number(data.get("m_FlexibleWidth"), -1), "FlexibleHeight": number(data.get("m_FlexibleHeight"), -1),
                                  "Ignore": number(data.get("m_IgnoreLayout")) > .5}


class FitterPart(Part):
    scripts = ("ContentSizeFitter",)

    def put(self, ctx, parts, data):
        parts["ContentSizeFitter"] = {"Width": number(data.get("m_HorizontalFit")) > .5, "Height": number(data.get("m_VerticalFit")) > .5}


class MaskPart(Part):
    scripts = ("Mask", "RectMask2D")

    def put(self, ctx, parts, data):
        parts["Mask"] = {}


class ScrollPart(Part):
    scripts = ("ScrollRect",)

    def put(self, ctx, parts, data):
        parts["ScrollRect"] = {}


def font_of(files, bring, guid):
    """Шрифт TextMeshPro: сам файл .ttf/.otf, из которого его сделали."""
    asset = files.find(guid) if guid else None
    if asset is None or not asset.exists():
        return ""
    with open(asset, encoding="utf-8", errors="replace") as f:
        found = re.search(r"m_SourceFontFile: \{fileID: \d+, guid: (\w+)", f.read(200000))
    return bring(found[1]) if found else ""


def border_of(files, guid):
    """Рамка Sliced из .meta картинки (spriteBorder), самая широкая сторона."""
    source = files.find(guid) if guid else None
    meta = Path(f"{source}.meta") if source else None
    if meta is None or not meta.exists():
        return 0.0
    found = re.search(r"spriteBorder: \{x: ([\d.]+), y: ([\d.]+), z: ([\d.]+), w: ([\d.]+)\}", meta.read_text(encoding="utf-8", errors="replace"))
    return max(float(v) for v in found.groups()) if found else 0.0


class LocalizePart(Part):
    """Её LocalizeText (пакет PG.Localization): ключ строки. Таблицы её CSV наш движок читает как есть (LOCALIZATION.md)."""
    scripts = ("LocalizeText",)

    def put(self, ctx, parts, data):
        parts["LocalizeText"] = {"Key": str(data.get("_key") or data.get("m_Key") or "")}


UI_PARTS = [CanvasPart(), GroupPart(), ImagePart(), TextPart(), ButtonPart(), TogglePart(), SliderPart(), RowPart(), ColumnPart(), ElementPart(), FitterPart(), MaskPart(), ScrollPart(), LocalizePart()]


def draw_built_in(name, target):
    """Галочка или стрелка вместо встроенных картинок Unity: белые, цвет даёт Image."""
    from PyQt6.QtCore import QPointF, Qt
    from PyQt6.QtGui import QImage, QPainter, QPen, QPolygonF
    image = QImage(64, 64, QImage.Format.Format_ARGB32)
    image.fill(Qt.GlobalColor.transparent)
    p = QPainter(image)
    p.setRenderHint(QPainter.RenderHint.Antialiasing)
    if name == "Checkmark":
        p.setPen(QPen(Qt.GlobalColor.white, 9, cap=Qt.PenCapStyle.RoundCap, join=Qt.PenJoinStyle.RoundJoin))
        p.drawPolyline(QPolygonF([QPointF(12, 33), QPointF(26, 47), QPointF(52, 17)]))
    else:
        p.setPen(Qt.PenStyle.NoPen)
        p.setBrush(Qt.GlobalColor.white)
        p.drawPolygon(QPolygonF([QPointF(14, 22), QPointF(50, 22), QPointF(32, 44)]))
    p.end()
    target.parent.mkdir(parents=True, exist_ok=True)
    image.save(str(target))
