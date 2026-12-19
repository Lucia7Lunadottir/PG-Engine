"""Поля самого графа и слои — несколько графов в одном файле (слои «Аниматора»). Есть у вида, если на C# у класса вида
есть открытые поля (поля графа: параметры) или вложенный наследник GraphLayer (слои: вес, маска).

В документе они живут в том же разделе, что узлы, служебными записями — так их правки идут через Document.edit() и
Ctrl+Z, как всё остальное:
    {"type": "@graph", "file": …, "values": {поля графа}}                   — одна на файл
    {"type": "@layer", "file": …, "order": 0, "values": {"Name": …, поля слоя}}  — по одной на слой
У узла слоя — "layer": id слоя. В файле: "values" и "layers": [{"id", "name", "values"}] наверху, у узла — "layer"."""
from . import graph_kinds, schema

GRAPH = "@graph"
LAYER = "@layer"
FIRST_LAYER = "Base Layer"


def is_service(record):
    """Запись — не узел и не провод, а поля графа или слой."""
    return record["type"] in (GRAPH, LAYER)


def kind_name(file):
    """Имя вида по файлу; пусто — не свой вид."""
    kind = graph_kinds.of_file(file)
    return kind.name if kind else graph_kinds.window_kind(file)


def graph_fields(file):
    """Поля самого графа этого файла: кортеж Field (пусто — у вида их нет)."""
    return graph_kinds.GRAPH_FIELDS.get(kind_name(file), ())


def layer_type(file):
    """Вид слоя этого файла: NodeType (поля: Name и поля GraphLayer); None — у вида слоёв нет."""
    return graph_kinds.LAYERS.get(kind_name(file))


def settings_of(records):
    """id записи полей графа среди записей одного файла; пусто — её нет."""
    return next((record_key for record_key, record in records.items() if record["type"] == GRAPH), "")


def layers_of(records):
    """Слои среди записей одного файла по порядку: [(id, запись)]."""
    found = [(record_key, record) for record_key, record in records.items() if record["type"] == LAYER]
    return sorted(found, key=lambda pair: pair[1].get("order", 0))


def from_file(raw, kind, make_id):
    """Служебные записи из файла: {id: запись}. Слой без узлов — тоже слой; у вида со слоями их не меньше одного,
    узлы без слоя (файл записан до слоёв) — в первом."""
    records = {}
    fields = graph_kinds.GRAPH_FIELDS.get(kind, ())
    if fields:
        records[make_id()] = {"type": GRAPH, "values": schema.fill(raw.get("values"), fields)}
    layer = graph_kinds.LAYERS.get(kind)
    if layer is None:
        return records
    for order, about in enumerate(raw.get("layers") or []):
        values = {**(about.get("values") or {}), "Name": str(about.get("name", ""))}
        records[str(about.get("id") or make_id())] = {"type": LAYER, "order": order, "values": schema.fill(values, layer.fields)}
    if not records or all(record["type"] != LAYER for record in records.values()):
        records[make_id()] = {"type": LAYER, "order": 0, "values": schema.fill({"Name": FIRST_LAYER}, layer.fields)}
    return records


def put_in_first_layer(records):
    """Узлы без слоя (или со слоем, которого нет) — в первый слой."""
    layers = layers_of(records)
    if not layers:
        return
    known = {layer_key for layer_key, _layer in layers}
    for record in records.values():
        if not is_service(record) and record["type"] != "link" and record.get("layer", "") not in known:
            record["layer"] = layers[0][0]


def to_file(records):
    """Служебные записи → то, что лежит в файле наверху: {"values": …, "layers": […]} (пустое не пишется)."""
    top = {}
    settings = settings_of(records)
    if settings:
        top["values"] = records[settings]["values"]
    layers = layers_of(records)
    if layers:
        top["layers"] = [{"id": layer_key, "name": layer["values"].get("Name", ""),
                          "values": {name: value for name, value in layer["values"].items() if name != "Name"}} for layer_key, layer in layers]
    return top


def last_layers(items, ids):
    """Слои из ids, после удаления которых у файла не осталось бы ни одного слоя: их не удалять."""
    kept = set()
    files = {items[item_id].get("file", "") for item_id in ids if items[item_id]["type"] == LAYER}
    for file in files:
        layers = [layer_key for layer_key, layer in items.items() if layer["type"] == LAYER and layer.get("file", "") == file]
        if all(layer_key in ids for layer_key in layers):
            kept.add(layers[0])
    return kept
