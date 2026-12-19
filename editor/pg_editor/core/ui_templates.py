"""Готовые меню игры для «＋ → Интерфейс»: главное меню, меню паузы, настройки, окно диалога — страницы HTML и объекты сцены.

Файлы ложатся в папку проекта Interface и дальше принадлежат игре: их правят на вкладке «Интерфейс», в «Языках»
или в любой программе. Уже лежащий файл с тем же именем не перезаписывается — второй шаблон берёт то, что есть.
Поведение — в событиях UI Document (поле Events), без кода: какой кнопкой что открыть, видно в «Свойствах».
"""
from pathlib import Path

from . import schema
from .document import new_id
from .field_choices import WHOLE_PAGE

FOLDER = "Interface"
MAIN_MENU_PAGE = f"{FOLDER}/Главное меню.html"
PAUSE_PAGE = f"{FOLDER}/Пауза.html"
SETTINGS_PAGE = f"{FOLDER}/Настройки.html"
STYLE = f"{FOLDER}/Меню.css"
DIALOGUE_PAGE = f"{FOLDER}/Диалог.html"
DIALOGUE_STYLE = f"{FOLDER}/Диалог.css"
WORDS = f"{FOLDER}/Interface.csv"

LANGUAGES = ("Russian", "English", "Ukrainian", "Spanish", "German", "French", "Italian", "Portuguese", "Japanese",
             "ChineseSimplified", "Korean", "Polish", "Turkish")
OWN_NAMES = ("Русский", "English", "Українська", "Español", "Deutsch", "Français", "Italiano", "Português", "日本語",
             "简体中文", "한국어", "Polski", "Türkçe")

# ключ -> слова на языках LANGUAGES, по порядку
TRANSLATIONS = {
    "title": ("Название игры", "Game Title", "Назва гри", "Título del juego", "Spieltitel", "Titre du jeu", "Titolo del gioco", "Título do jogo", "ゲームタイトル", "游戏名称", "게임 제목", "Tytuł gry", "Oyun Adı"),
    "play": ("Играть", "Play", "Грати", "Jugar", "Spielen", "Jouer", "Gioca", "Jogar", "プレイ", "开始游戏", "플레이", "Graj", "Oyna"),
    "settings": ("Настройки", "Settings", "Налаштування", "Ajustes", "Einstellungen", "Paramètres", "Impostazioni", "Configurações", "設定", "设置", "설정", "Ustawienia", "Ayarlar"),
    "quit": ("Выход", "Quit", "Вихід", "Salir", "Beenden", "Quitter", "Esci", "Sair", "終了", "退出", "종료", "Wyjdź", "Çıkış"),
    "resume": ("Продолжить", "Resume", "Продовжити", "Continuar", "Fortsetzen", "Reprendre", "Riprendi", "Continuar", "再開", "继续", "계속", "Wznów", "Devam et"),
    "to-menu": ("В главное меню", "Main Menu", "До головного меню", "Menú principal", "Hauptmenü", "Menu principal", "Menu principale", "Menu principal", "メインメニュー", "主菜单", "메인 메뉴", "Menu główne", "Ana menü"),
    "paused": ("Пауза", "Paused", "Пауза", "Pausa", "Pause", "Pause", "Pausa", "Pausa", "ポーズ", "暂停", "일시 정지", "Pauza", "Duraklatıldı"),
    "choose": ("выбрать", "select", "вибрати", "seleccionar", "auswählen", "choisir", "seleziona", "selecionar", "決定", "选择", "선택", "wybierz", "seç"),
    "back": ("Назад", "Back", "Назад", "Atrás", "Zurück", "Retour", "Indietro", "Voltar", "戻る", "返回", "뒤로", "Wstecz", "Geri"),
    "graphics": ("Графика", "Graphics", "Графіка", "Gráficos", "Grafik", "Graphismes", "Grafica", "Gráficos", "グラフィック", "画面", "그래픽", "Grafika", "Grafik"),
    "quality": ("Качество", "Quality", "Якість", "Calidad", "Qualität", "Qualité", "Qualità", "Qualidade", "品質", "画质", "품질", "Jakość", "Kalite"),
    "sound": ("Звук", "Sound", "Звук", "Sonido", "Ton", "Son", "Audio", "Som", "サウンド", "声音", "사운드", "Dźwięk", "Ses"),
    "language": ("Язык", "Language", "Мова", "Idioma", "Sprache", "Langue", "Lingua", "Idioma", "言語", "语言", "언어", "Język", "Dil"),
    "fullscreen": ("Полный экран", "Fullscreen", "Повний екран", "Pantalla completa", "Vollbild", "Plein écran", "Schermo intero", "Tela cheia", "フルスクリーン", "全屏", "전체 화면", "Pełny ekran", "Tam ekran"),
    "vsync": ("Вертикальная синхронизация", "V-Sync", "Вертикальна синхронізація", "Sincronización vertical", "V-Sync", "Synchro verticale", "V-Sync", "Sincronização vertical", "垂直同期", "垂直同步", "수직 동기화", "Synchronizacja pionowa", "Dikey senkronizasyon"),
    "post-processing": ("Постобработка", "Post-processing", "Постобробка", "Posprocesado", "Nachbearbeitung", "Post-traitement", "Post-elaborazione", "Pós-processamento", "ポストプロセス", "后期处理", "후처리", "Przetwarzanie końcowe", "Son işlem"),
    "render-scale": ("Чёткость картинки", "Render resolution", "Чіткість зображення", "Resolución de renderizado", "Renderauflösung", "Résolution de rendu", "Risoluzione di rendering", "Resolução de renderização", "描画解像度", "渲染分辨率", "렌더링 해상도", "Rozdzielczość renderowania", "İşleme çözünürlüğü"),
    "shadows": ("Тени", "Shadows", "Тіні", "Sombras", "Schatten", "Ombres", "Ombre", "Sombras", "影", "阴影", "그림자", "Cienie", "Gölgeler"),
    "shadow-distance": ("Дальность теней", "Shadow distance", "Дальність тіней", "Distancia de sombras", "Schattenweite", "Distance des ombres", "Distanza ombre", "Distância das sombras", "影の距離", "阴影距离", "그림자 거리", "Zasięg cieni", "Gölge mesafesi"),
    "reflections": ("Отражения", "Reflections", "Відображення", "Reflejos", "Reflexionen", "Reflets", "Riflessi", "Reflexos", "反射", "反射", "반사", "Odbicia", "Yansımalar"),
    "grass": ("Трава", "Grass", "Трава", "Hierba", "Gras", "Herbe", "Erba", "Grama", "草", "草地", "풀", "Trawa", "Çimen"),
    "water": ("Вода", "Water", "Вода", "Agua", "Wasser", "Eau", "Acqua", "Água", "水", "水面", "물", "Woda", "Su"),
    "fog": ("Туман", "Fog", "Туман", "Niebla", "Nebel", "Brouillard", "Nebbia", "Neblina", "霧", "雾", "안개", "Mgła", "Sis"),
    "lighting": ("Освещение", "Lighting", "Освітлення", "Iluminación", "Beleuchtung", "Éclairage", "Illuminazione", "Iluminação", "ライティング", "光照", "조명", "Oświetlenie", "Aydınlatma"),
    "off": ("Выкл.", "Off", "Вимк.", "No", "Aus", "Désactivé", "No", "Desligado", "オフ", "关", "끄기", "Wył.", "Kapalı"),
    "none": ("Нет", "None", "Немає", "Ninguna", "Keine", "Aucune", "Nessuna", "Nenhuma", "なし", "无", "없음", "Brak", "Yok"),
    "low": ("Низкое", "Low", "Низька", "Baja", "Niedrig", "Basse", "Bassa", "Baixa", "低", "低", "낮음", "Niska", "Düşük"),
    "medium": ("Среднее", "Medium", "Середня", "Media", "Mittel", "Moyenne", "Media", "Média", "中", "中", "보통", "Średnia", "Orta"),
    "high": ("Высокое", "High", "Висока", "Alta", "Hoch", "Haute", "Alta", "Alta", "高", "高", "높음", "Wysoka", "Yüksek"),
    "near": ("Близко", "Near", "Близько", "Cerca", "Nah", "Proche", "Vicina", "Perto", "近い", "近", "가까이", "Blisko", "Yakın"),
    "middle": ("Средне", "Medium", "Середньо", "Media", "Mittel", "Moyenne", "Media", "Média", "普通", "中", "보통", "Średnio", "Orta"),
    "far": ("Далеко", "Far", "Далеко", "Lejos", "Weit", "Loin", "Lontana", "Longe", "遠い", "远", "멀리", "Daleko", "Uzak"),
    "farthest": ("Очень далеко", "Very far", "Дуже далеко", "Muy lejos", "Sehr weit", "Très loin", "Molto lontana", "Muito longe", "とても遠い", "很远", "아주 멀리", "Bardzo daleko", "Çok uzak"),
    "master-volume": ("Общая громкость", "Master volume", "Загальна гучність", "Volumen general", "Gesamtlautstärke", "Volume général", "Volume generale", "Volume geral", "全体音量", "总音量", "전체 음량", "Głośność ogólna", "Ana ses"),
    "music": ("Музыка", "Music", "Музика", "Música", "Musik", "Musique", "Musica", "Música", "音楽", "音乐", "음악", "Muzyka", "Müzik"),
    "effects": ("Эффекты", "Effects", "Ефекти", "Efectos", "Effekte", "Effets", "Effetti", "Efeitos", "効果音", "音效", "효과음", "Efekty", "Efektler"),
    "voices": ("Голоса", "Voices", "Голоси", "Voces", "Stimmen", "Voix", "Voci", "Vozes", "ボイス", "语音", "음성", "Głosy", "Sesler"),
    "next": ("Дальше", "Next", "Далі", "Siguiente", "Weiter", "Suivant", "Avanti", "Próximo", "次へ", "继续", "다음", "Dalej", "İleri"),
    "game-language": ("Язык игры", "Game language", "Мова гри", "Idioma del juego", "Spielsprache", "Langue du jeu", "Lingua del gioco", "Idioma do jogo", "ゲーム言語", "游戏语言", "게임 언어", "Język gry", "Oyun dili"),
}
KEY_PREFIX = "interface."


def _word(key):
    """Русское слово ключа и атрибут перевода: data-key="interface.play">Играть."""
    return f'data-key="{KEY_PREFIX}{key}">{TRANSLATIONS[key][0]}'


def _words_table():
    header = ",".join(("key", *LANGUAGES))
    rows = [",".join((KEY_PREFIX + key, *(_csv(word) for word in words))) for key, words in TRANSLATIONS.items()]
    return "\r\n".join((header, *rows)) + "\r\n"


def _csv(text):
    return f'"{text}"' if "," in text or '"' in text else text


STYLE_TEXT = """/* Общий вид меню, паузы и настроек. Цвета — в :root, остальное берёт их отсюда. */
:root {
  --text: #e8e4f4;
  --dim: #9b94b8;
  --accent: #8a6ae0;
  --accent-dark: #3d2a73;
  --panel: rgba(22, 17, 38, .92);
}

body { color: var(--text) }
.screen { position: absolute; inset: 0;
          background: radial-gradient(circle at 50% 40%, #2a2045 0%, #120e20 70%) }
.see-through { background: radial-gradient(circle at 50% 45%, rgba(20,16,40,.55) 0%, rgba(8,6,16,.88) 100%) }

.box { position: absolute; left: 50%; top: 22%; width: 900px; transform: translate(-450px, 0);
       display: flex; flex-direction: column; align-items: center }
h1 { font-size: 46px; letter-spacing: 6px; margin: 0; text-transform: uppercase; white-space: nowrap;
     text-shadow: 0 0 18px rgba(138,106,224,.8) }
h2 { font-size: 30px; letter-spacing: 4px; margin: 0 0 14px 0; text-transform: uppercase }
hr { margin: 18px 0 26px 0; width: 260px; border: 0; height: 1px;
     background: linear-gradient(to right, rgba(232,228,244,0), rgba(232,228,244,.8), rgba(232,228,244,0)) }

.menu { width: 320px; display: flex; flex-direction: column; gap: 10px }
button { font-size: 22px; letter-spacing: 2px; color: var(--text); padding: 12px 22px; border-radius: 6px;
         background: rgba(61,42,115,.45); border-left: 2px solid rgba(155,148,184,.35); transition: all .2s }
button:hover, button:focus { color: #ffffff; background: rgba(138,106,224,.55); border-left: 3px solid #ffffff;
                             transform: translate(8px, 0) }
button:active { background: var(--accent-dark) }

.footer { position: absolute; left: 0; right: 0; bottom: 28px; display: flex; flex-direction: column; align-items: center }
.hint { display: flex; gap: 8px; font-size: 15px; color: var(--dim) }

/* настройки */
.panel { position: absolute; left: 50%; top: 60px; bottom: 60px; width: 720px; transform: translate(-360px, 0);
         background: var(--panel); border-radius: 14px; padding: 28px 36px; display: flex; flex-direction: column;
         box-shadow: 0 10px 40px rgba(0,0,0,.6) }
.tabs { display: flex; gap: 8px; margin: 0 0 18px 0 }
.tab { font-size: 18px; padding: 8px 18px; background: rgba(61,42,115,.35) }
.tab:hover, .tab:focus { transform: translate(0, 0) }
.tabs .selected { background: var(--accent); color: #ffffff }
.section { display: flex; flex-direction: column; gap: 10px; overflow: auto }
.row { display: flex; align-items: center; justify-content: space-between; padding: 6px 10px; border-radius: 6px }
.row:hover { background: rgba(138,106,224,.15) }
.row span { font-size: 19px }
.wide { width: 280px; font-size: 18px }
.back { margin: 18px 0 0 0; width: 200px }
"""


def _row(label, control):
    return f'    <div class="row"><span {_word(label)}</span>{control}</div>'


def _select(element_id, call, options, chosen):
    """options: [(значение, ключ слова)]; chosen — какое значение выбрано сначала."""
    items = "".join(f'<option value="{value}" {"selected " if value == chosen else ""}{_word(key)}</option>' for value, key in options)
    return f'<select id="{element_id}" class="wide" onchange="{call}">{items}</select>'


def _check(element_id, call, on=True):
    return f'<input id="{element_id}" type="checkbox"{" checked" if on else ""} onchange="{call}">'


def _volume(element_id, group):
    return f'<input id="{element_id}" class="wide" type="range" min="0" max="1" step="0.05" value="1" onchange="Settings.{group}Volume">'


OFF_LOW_MEDIUM_HIGH = [("0", "off"), ("1", "low"), ("2", "medium"), ("3", "high")]
LOW_MEDIUM_HIGH = [("0", "low"), ("1", "medium"), ("2", "high")]


def _settings_text():
    sections = {
        "graphics": [
            _row("fullscreen", _check("fullscreen", "Settings.Fullscreen")),
            _row("vsync", _check("vsync", "Settings.VSync")),
            _row("post-processing", _check("post-processing", "Settings.PostProcessing")),
            _row("render-scale", '<select id="render-scale" class="wide" onchange="Settings.RenderScale"><option value="1" selected>100 %</option>'
                                 '<option value="0.77">77 %</option><option value="0.67">67 %</option><option value="0.5">50 %</option></select>'),
        ],
        "quality": [
            _row("shadows", _select("shadows", "Settings.ShadowLevel", [("0", "off"), ("1", "low"), ("2", "high")], "2")),
            _row("shadow-distance", _select("shadow-distance", "Settings.ShadowDistanceLevel", [("0", "near"), ("1", "middle"), ("2", "far"), ("3", "farthest")], "3")),
            _row("reflections", _select("reflections", "Settings.ReflectionLevel", OFF_LOW_MEDIUM_HIGH, "3")),
            _row("grass", _select("grass", "Settings.GrassLevel", [("0", "none"), ("1", "low"), ("2", "medium"), ("3", "high")], "3")),
            _row("water", _select("water", "Settings.WaterLevel", LOW_MEDIUM_HIGH, "2")),
            _row("fog", _select("fog", "Settings.FogLevel", [("0", "off"), ("1", "low"), ("2", "high")], "2")),
            _row("lighting", _select("lighting", "Settings.LightingLevel", LOW_MEDIUM_HIGH, "2")),
        ],
        "sound": [_row(key, _volume(f"volume-{group.lower()}", group))
                  for key, group in (("master-volume", "Master"), ("music", "Music"), ("effects", "Effects"), ("voices", "Voice"))],
        "language": [_row("game-language", '<select id="game-language" class="wide" onchange="Object.SetLanguage">' + "".join(
            f'<option value="{language}"{" selected" if index == 0 else ""}>{own}</option>'
            for index, (language, own) in enumerate(zip(LANGUAGES, OWN_NAMES))) + "</select>")],
    }
    tabs = "\n".join(f'    <button id="tab-{name}" class="tab{" selected" if index == 0 else ""}" data-show="#{name}" {_word(name)}</button>'
                     for index, name in enumerate(sections))
    bodies = "\n".join(f'  <div id="{name}" class="section"{"" if index == 0 else " style=\"display: none\""}>\n' + "\n".join(rows) + "\n  </div>"
                       for index, (name, rows) in enumerate(sections.items()))
    return f"""<!doctype html>
<html><head><meta charset="utf-8"><link rel="stylesheet" href="Меню.css"></head>
<body>
<!-- Настройки игрока. Вкладка — кнопка с data-show: показывает свой раздел, Q/E и бамперы листают вкладки.
     onchange="Settings.…" сразу меняет настройку игры; номер в value — уровень (0 — самый низкий). -->
<div class="screen see-through"></div>
<div class="panel" modal>
  <h2 {_word("settings")}</h2>
  <div class="tabs" tabs>
{tabs}
  </div>
{bodies}
  <button id="close" class="back" {_word("back")}</button>
</div>
</body></html>
"""


def _menu_text(title_key, buttons, see_through):
    items = "\n".join(f'    <button id="{element_id}"{" autofocus" if index == 0 else ""} {_word(key)}</button>'
                      for index, (element_id, key) in enumerate(buttons))
    return f"""<!doctype html>
<html><head><meta charset="utf-8"><link rel="stylesheet" href="Меню.css"></head>
<body>
<div class="screen{" see-through" if see_through else ""}"></div>
<div class="box">
  <h1 {_word(title_key)}</h1>
  <hr>
  <div class="menu">
{items}
  </div>
</div>
<div class="footer"><div class="hint"><span data-prompt="submit"></span><span>—</span><span {_word("choose")}</span></div></div>
</body></html>
"""


DIALOGUE_STYLE_TEXT = """/* Окно диалога: внизу экрана — кто говорит, реплика, ответы. Цвета — как у меню. */
:root {
  --text: #e8e4f4;
  --dim: #9b94b8;
  --accent: #8a6ae0;
  --panel: rgba(22, 17, 38, .92);
}

.dialogue { position: absolute; left: 50%; bottom: 40px; width: 1000px; transform: translate(-500px, 0);
            background: var(--panel); border-radius: 14px; padding: 22px 30px; color: var(--text);
            display: flex; flex-direction: column; gap: 12px; box-shadow: 0 10px 40px rgba(0,0,0,.6) }
.speaker { font-size: 22px; font-weight: bold; letter-spacing: 2px; color: var(--accent) }
.line { font-size: 24px; line-height: 1.5 }
.answers { display: flex; flex-direction: column; gap: 8px }
.answers button { font-size: 21px; text-align: left; color: var(--text); padding: 10px 18px; border-radius: 6px;
                  background: rgba(61,42,115,.45); border-left: 2px solid rgba(155,148,184,.35) }
.answers button:hover, .answers button:focus { color: #ffffff; background: rgba(138,106,224,.55); border-left: 3px solid #ffffff }
.next { align-self: flex-end; font-size: 18px; color: var(--dim); padding: 6px 16px; border-radius: 6px; background: rgba(61,42,115,.35) }
.next:hover { color: #ffffff; background: rgba(138,106,224,.55) }
"""


def _dialogue_text():
    """Окно диалога. Его элементы по id заполняет движок (DialogueSystem): кто говорит, реплика, ответы, «Дальше»."""
    return f"""<!doctype html>
<html><head><meta charset="utf-8"><link rel="stylesheet" href="Диалог.css"></head>
<body>
<div class="dialogue">
  <div id="dialogue-speaker" class="speaker"></div>
  <div id="dialogue-line" class="line"></div>
  <div id="dialogue-answers" class="answers"></div>
  <button id="dialogue-next" class="next" {_word("next")}</button>
</div>
</body></html>
"""


FILES = {
    STYLE: lambda: STYLE_TEXT,
    DIALOGUE_STYLE: lambda: DIALOGUE_STYLE_TEXT,
    DIALOGUE_PAGE: _dialogue_text,
    WORDS: _words_table,
    SETTINGS_PAGE: _settings_text,
    MAIN_MENU_PAGE: lambda: _menu_text("title", [("play", "play"), ("settings", "settings"), ("quit", "quit")], False),
    PAUSE_PAGE: lambda: _menu_text("paused", [("resume", "resume"), ("settings", "settings"), ("menu", "to-menu"), ("quit", "quit")], True),
}


def write_files(project):
    """Положить файлы шаблона в проект; уже лежащие не трогать. Возвращает пути, которые записаны сейчас."""
    written = []
    for relative, text in FILES.items():
        path = Path(project) / relative
        if path.exists():
            continue
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text(), encoding="utf-8", newline="")
        written.append(relative)
    _add_missing_words(Path(project) / WORDS)
    return written


def _add_missing_words(table):
    """Таблица слов уже лежала (от прошлого шаблона): дописать в конец строки новых ключей. Её строки не трогать."""
    text = table.read_text(encoding="utf-8")
    keys = {line.split(",", 1)[0] for line in text.splitlines()}
    missing = [key for key in TRANSLATIONS if KEY_PREFIX + key not in keys]
    if not missing:
        return
    rows = [",".join((KEY_PREFIX + key, *(_csv(word) for word in TRANSLATIONS[key]))) for key in missing]
    ending = "" if text.endswith(("\n", "\r")) else "\r\n"
    with table.open("a", encoding="utf-8", newline="") as file:
        file.write(ending + "\r\n".join(rows) + "\r\n")


def _call(target, method, value=None):
    return {"object": target, "call": method, "value": value}


def _event(element, calls, on="Click"):
    return {"Element": element, "On": on, "Call": calls}


class SceneBuilder:
    """Объекты одного шаблона: записи сцены по порядку, первая — корень."""

    def __init__(self, doc, parent):
        self.doc = doc
        self.records = {}
        self.order = doc.next_order("scene")
        self.parent = parent

    def add(self, name, parent, components, active=True):
        item_id = new_id()
        filled = {key: {**schema.defaults(schema.COMPONENTS[key]), **values} for key, values in {"Transform": {}, **components}.items()}
        self.records[item_id] = {"name": name, "parent": parent, "active": active, "folder": False, "order": self.order, "components": filled}
        self.order += 1
        return item_id

    def page(self, name, parent, file, order, events, active=True, more=None):
        return self.add(name, parent, {"UiDocument": {"Page": file, "Order": order, "Events": events}, **(more or {})}, active)

    def settings(self, parent):
        """Страница настроек (выключена): «Назад» и Esc закрывают её."""
        settings_id = new_id()
        close = [_call(settings_id, "GameObject.SetActive", False)]
        made = self.page("Настройки – Страница", parent, SETTINGS_PAGE, 10, [_event("close", close), _event(WHOLE_PAGE, close, "Back")], active=False)
        self.records[settings_id] = self.records.pop(made)
        return settings_id

    def put(self, title):
        self.doc.edit(title, "scene", self.records)
        root = next(iter(self.records))
        self.doc.select("scene", [root])
        return root


def _scenes(project, current):
    """Сцены проекта, кроме открытой: [(путь в проекте)]. Меню — те, в чьём имени есть «menu» или «меню»."""
    if not project:
        return [], []
    root = Path(project)
    found = sorted(str(path.relative_to(root)).replace("\\", "/") for path in root.rglob("*.pgscene"))
    others = [path for path in found if not current or (root / path).resolve() != Path(current).resolve()]
    menus = [path for path in others if "menu" in path.lower() or "меню" in path.lower()]
    return menus, [path for path in others if path not in menus]


class UiTemplate:
    """Одна строка «＋ → Интерфейс». build — объекты сцены; файлы общие для всех шаблонов."""
    title = ""

    def create(self, doc, project, current_scene=None, parent=None):
        if project:
            write_files(project)
        builder = SceneBuilder(doc, parent)
        self.build(builder, *_scenes(project, current_scene), parent)
        return builder.put(self.title)

    def build(self, builder, menu_scenes, game_scenes, parent):
        raise NotImplementedError


class MainMenuTemplate(UiTemplate):
    """Главное меню: «Играть» открывает сцену игры, «Настройки», «Выход». Курсор свободен."""
    title = "preset.ui_main_menu"

    def build(self, builder, menu_scenes, game_scenes, parent):
        root = builder.add("Главное меню", parent, {})
        page = new_id()
        settings = builder.settings(root)
        play_scene = (game_scenes or [""])[0]
        events = [_event("play", [_call(page, "Object.LoadScene", play_scene)]),
                  _event("settings", [_call(settings, "GameObject.SetActive", True)]),
                  _event("quit", [_call(page, "Object.Quit")])]
        made = builder.page("Главное меню – Страница", root, MAIN_MENU_PAGE, 0, events, more={"MenuCursor": {}})
        builder.records[page] = builder.records.pop(made)


class PauseMenuTemplate(UiTemplate):
    """Меню паузы: Esc и Start открывают и закрывают, время стоит, «Настройки», «В главное меню», «Выход»."""
    title = "preset.ui_pause_menu"

    def build(self, builder, menu_scenes, game_scenes, parent):
        root = builder.add("Меню паузы", parent, {})
        page = new_id()
        settings = builder.settings(root)
        resume = [_call(root, "PauseMenu.Resume")]
        menu_scene = (menu_scenes or [""])[0]
        events = [_event("resume", resume),
                  _event("settings", [_call(settings, "GameObject.SetActive", True)]),
                  _event("menu", [*resume, _call(root, "Object.LoadScene", menu_scene)]),
                  _event("quit", [_call(root, "Object.Quit")]),
                  _event(WHOLE_PAGE, resume, "Back")]
        made = builder.page("Пауза – Страница", root, PAUSE_PAGE, 5, events, active=False)
        builder.records[page] = builder.records.pop(made)
        builder.records[root]["components"]["PauseMenu"] = {**schema.defaults(schema.COMPONENTS["PauseMenu"]), "Page": page}


class DialogueTemplate(UiTemplate):
    """Окно диалога: страница внизу экрана (выключена) и DialogueBox рядом. Разговор начинает Talk на собеседнике."""
    title = "preset.ui_dialogue"

    def build(self, builder, menu_scenes, game_scenes, parent):
        root = builder.add("Окно диалога", parent, {})
        page = new_id()
        made = builder.page("Диалог – Страница", root, DIALOGUE_PAGE, 4, [], active=False)
        builder.records[page] = builder.records.pop(made)
        builder.records[root]["components"]["DialogueBox"] = {**schema.defaults(schema.COMPONENTS["DialogueBox"]), "Page": page}


TEMPLATES = {"ui_main_menu": MainMenuTemplate(), "ui_pause_menu": PauseMenuTemplate(), "ui_dialogue": DialogueTemplate()}


def create(doc, name, project, current_scene=None, parent=None):
    """Пункт «＋ → Интерфейс → Главное меню / Меню паузы»: файлы в проект, объекты в сцену — одной отменой."""
    return TEMPLATES[name].create(doc, project, current_scene, parent)
