"""
Разнести «кортежные» присваивания Python по строке на каждое — как в движке engine/tools/one_per_line.py.

Было:
    self.doc, self.section, self.ids = doc, "scene", []      # что показано
Стало:
    # что показано
    self.doc = doc
    self.section = "scene"
    self.ids = []

Не трогает то, где порядок важен:
    a, b = b, a                       — справа читают то, что слева присваивают (обмен местами);
    self.a, self.b = A(), B(self)     — B получает self и мог бы прочитать уже новое self.a;
    x, y = point                      — справа не перечисление, а распаковка одного значения;
    строки, продолжающиеся на следующей (скобка не закрыта), и с несколькими операторами через «;».

После правки файл должен собираться (compile), иначе он не записывается.

Запуск:
    python3 editor/tools/one_per_line.py editor/pg_editor            — показать, сколько строк разнесёт
    python3 editor/tools/one_per_line.py editor/pg_editor --write    — разнести
"""
import ast
import sys
from pathlib import Path


def names_in(node):
    """Все имена и цепочки атрибутов внутри выражения: {"x", "self", "self.doc", "self.doc.data"…}."""
    found = set()
    for sub in ast.walk(node):
        if isinstance(sub, (ast.Name, ast.Attribute)):
            found.add(ast.unparse(sub))
    return found


def passes_self(node, bases):
    """Справа в вызов передан сам объект, поля которого присваиваются слева (B(self))."""
    for sub in ast.walk(node):
        if isinstance(sub, ast.Call):
            for arg in [*sub.args, *(keyword.value for keyword in sub.keywords)]:
                if isinstance(arg, ast.Name) and arg.id in bases:
                    return True
    return False


def splittable(statement):
    """Присваивание `a, b = x, y`, которое можно выполнить по очереди без перемены смысла."""
    if not isinstance(statement, ast.Assign) or len(statement.targets) != 1:
        return False
    targets = statement.targets[0]
    values = statement.value
    if not isinstance(targets, ast.Tuple) or not isinstance(values, ast.Tuple):
        return False
    if len(targets.elts) != len(values.elts) or len(targets.elts) < 2:
        return False
    if any(isinstance(elt, ast.Starred) or not isinstance(elt, (ast.Name, ast.Attribute)) for elt in targets.elts):
        return False
    if any(isinstance(elt, ast.Starred) for elt in values.elts):
        return False
    written = {ast.unparse(elt) for elt in targets.elts}
    if written & names_in(values):
        return False
    bases = {ast.unparse(elt.value) for elt in targets.elts if isinstance(elt, ast.Attribute)}
    return not passes_self(values, bases)


def trailing_comment(line, statement):
    """Комментарий после оператора на той же строке (или "")."""
    rest = line[statement.end_col_offset:]
    return rest.strip() if rest.strip().startswith("#") else ""


def rewrite(source):
    """(новый текст, сколько строк разнесено)."""
    tree = ast.parse(source)
    lines = source.split("\n")
    replace = {}
    for node in ast.walk(tree):
        body = getattr(node, "body", None)
        if not isinstance(body, list):
            continue
        for statement in body:
            if statement.lineno == statement.end_lineno and splittable(statement):
                replace[statement.lineno - 1] = statement
    for index, statement in sorted(replace.items(), reverse=True):
        line = lines[index]
        if line[:statement.col_offset].strip() or line[statement.end_col_offset:].strip().startswith(";"):
            continue                                    # несколько операторов на строке
        indent = line[:statement.col_offset]
        comment = trailing_comment(line, statement)
        new = [f"{indent}{comment}"] if comment else []
        for target, value in zip(statement.targets[0].elts, statement.value.elts):
            new.append(f"{indent}{ast.unparse(target)} = {ast.get_source_segment(source, value)}")
        lines[index:index + 1] = new
    text = "\n".join(lines)
    compile(text, "<rewritten>", "exec")
    return text, len(replace)


def main(args):
    root = Path(args[0])
    write = "--write" in args
    total = 0
    for path in sorted(root.rglob("*.py")):
        text = path.read_text(encoding="utf-8")
        new, count = rewrite(text)
        if count:
            total += count
            print(f"{count:4}  {path}")
            if write:
                path.write_text(new, encoding="utf-8")
    print(f"всего строк: {total}" + ("" if write else "  (ничего не записано: добавь --write)"))


if __name__ == "__main__":
    main(sys.argv[1:])
