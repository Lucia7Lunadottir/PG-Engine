"""ComputeShader: Kernel на видеокарте пишет в буфер, код игры читает посчитанное назад."""
from pg_editor.core import schema
from test_engine import built, wait
from test_play import game, play, errors, scripts, LINE, pony, build   # noqa: F401

KERNEL = """// каждому элементу — его номер, умноженный на Speed
Properties
{
    Buffer Points;
    Float Speed = 1;
}

Options { Group = 64; }

Kernel
{
    Points[Id.x] = float4(Id.x * Speed, 0, 0, 1);
}
"""


@built
def test_kernel_writes_a_buffer_and_the_game_reads_it_back(game, tmp_path):        # noqa: F811
    (tmp_path / "Double.pgcompute").write_text(KERNEL)
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    text = scripts.script_text("Mover").replace("    public float Speed = 2f;", "    public float Speed = 2f;\n    static ComputeShader work;\n    static ComputeBuffer points;\n    static bool told;")
    game.script.write_text(text.replace(LINE,
        'if (work == null) { points = new ComputeBuffer(256) { Read = true }; '
        'work = new ComputeShader(new ComputeShaderLink("Double.pgcompute")); '
        'work.SetBuffer("Points", points); work.SetFloat("Speed", 2); } '
        'work.Dispatch(points.Count); '
        'var back = new Vector4[256]; '
        'if (!told && points.GetData(back)) { told = true; Debug.Log("COMPUTE " + back[10].X + " " + back[255].X); }'))
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)
    game.doc.select("scene", [pony(game)])
    game.inspector.add_component("Mover")
    play(game)
    wait(lambda: any("COMPUTE" in message for _, message in game.lines), 20000)
    said = next(message for _, message in game.lines if "COMPUTE" in message)
    assert "COMPUTE 20 510" in said, said
    assert not errors(game), errors(game)


@built
def test_a_broken_kernel_is_a_console_error_not_a_crash(game, tmp_path):        # noqa: F811
    (tmp_path / "Bad.pgcompute").write_text("Properties { Buffer Points; }\nKernel { Points[Id.x] = nonsense(; }\n")
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    text = scripts.script_text("Mover").replace("    public float Speed = 2f;", "    public float Speed = 2f;\n    static ComputeShader work;\n    static ComputeBuffer points;")
    game.script.write_text(text.replace(LINE,
        'if (work == null) { points = new ComputeBuffer(8); work = new ComputeShader(new ComputeShaderLink("Bad.pgcompute")); '
        'work.SetBuffer("Points", points); } work.Dispatch(8);'))
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)
    game.doc.select("scene", [pony(game)])
    game.inspector.add_component("Mover")
    play(game)
    wait(lambda: any("Bad.pgcompute" in message for _, message in game.lines), 20000)
    assert game.play.playing


@built
def test_the_starter_from_the_project_menu_runs(game, tmp_path):        # noqa: F811
    from pg_editor.app import project_menu
    chosen = []

    class Link:
        failed = type("Signal", (), {"emit": staticmethod(lambda folder: chosen.append(("failed", folder)))})

        @staticmethod
        def rename(path):
            chosen.append(path)

    shaders = next(entry for entry in project_menu.new_items() if entry["do"] == "" and entry["items"])
    assert "compute_code" in [entry["do"] for entry in shaders["items"]]
    project_menu.NEW["compute_code"](Link, tmp_path, "")
    assert chosen and chosen[0].endswith("Compute.pgcompute"), chosen
    if not game.script.exists():
        game.workspace.new_script(game.script.parent, "mover")
    text = scripts.script_text("Mover").replace("    public float Speed = 2f;", "    public float Speed = 2f;\n    static ComputeShader work;\n    static ComputeBuffer points;\n    static bool told;")
    game.script.write_text(text.replace(LINE,
        'if (work == null) { points = new ComputeBuffer(64) { Read = true }; work = new ComputeShader(new ComputeShaderLink("Compute.pgcompute")); '
        'work.SetBuffer("Points", points); } work.Dispatch(64); '
        'if (!told && points.GetData(new Vector4[64])) { told = true; Debug.Log("STARTER RAN"); }'))
    build(game)
    assert not errors(game), errors(game)
    wait(lambda: schema.is_project_component("Mover"), 20000)
    game.doc.select("scene", [pony(game)])
    game.inspector.add_component("Mover")
    play(game)
    wait(lambda: any("STARTER RAN" in message for _, message in game.lines), 20000)
    assert not errors(game), errors(game)
