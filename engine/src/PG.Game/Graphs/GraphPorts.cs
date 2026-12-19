namespace PG;

// Типы проводов, которых нет среди типов C#. Поле такого типа — только кружок, в «Свойствах» его нет.

/// <summary>Провод любого значения: число, вектор, цвет — узел подстроится (математика Shader Graph и VFX Graph).</summary>
[GraphPort("any")]
public readonly struct AnyValue;

/// <summary>Два числа шейдера (UV, координаты на картинке).</summary>
[GraphPort("vec2")]
public readonly struct ShaderVector2;

/// <summary>Три числа шейдера: цвет, направление, место.</summary>
[GraphPort("vec3")]
public readonly struct ShaderVector3;

/// <summary>Картинка шейдера.</summary>
[GraphPort("texture")]
public readonly struct ShaderTexture;

/// <summary>Провод через точку-перегиб: принимает любой тип и отдаёт тот же.</summary>
[GraphPort("wire")]
public readonly struct PassThrough;

/// <summary>Поток частиц VFX Graph: от «Появления» через «Обновление» к «Выводу».</summary>
[GraphPort("particles")]
public readonly struct ParticleStream;

/// <summary>Список значений «Логики».</summary>
[GraphPort("array")]
public readonly struct ValueList;
