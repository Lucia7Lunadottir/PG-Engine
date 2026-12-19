using System;
using System.Numerics;
using PG;

/// <summary>Одна карта. Где ей быть, решает стол (CardTable); карта сама плавно идёт туда и меняет вид.</summary>
public partial struct Card : IComponent
{
    public TextureLink Face;                                 // лицо
    public TextureLink Back;                                 // рубашка
    public Vector2 Size = new Vector2(1.4f, 2f);             // ширина и высота, метров: по ним стол ловит мышь
    [Choice("Deck", "Hand", "Table")]
    public string StartsIn = "Hand";                         // где лежит в начале
    public float Speed = 14f;                                // как быстро догоняет своё место
    public string Kind = "";                                 // для рецептов; пусто — имя объекта (у копии префаба — как у префаба)
    public PrefabLink[] Parts;                               // на что разбирается; это же рецепт для крафта
    public bool SplitOnDoubleClick = true;                   // двойной щелчок разбирает карту

    public GameEvent OnClicked;                              // щёлкнули
    public GameEvent OnPlayed;                               // положили на стол
    public GameEvent OnDroppedOnCard;                        // бросили на другую карту: методу достанется, на какую
    public GameEvent OnSplit;                                // разобрали на части

    [HideInInspector] public int Number;
    [HideInInspector] public float Angle;
    [HideInInspector] public int ShownOrder;
    [HideInInspector] public int ShownSide;                  // 1 — лицо, 2 — рубашка, 0 — ещё не показывали
    [HideInInspector] public int ShownGlow;                  // 1 — подсвечена, 2 — нет

    void Start(ObjectLink self, in Transform transform)
    {
        Number = CardTable.Join(self, transform.Position, Size, StartsIn, Kind is { Length: > 0 } ? Kind : self.Name);
        ShownOrder = int.MinValue;
    }

    /// <summary>Разобрать на Parts — из «Логики» (CallComponent: Card, Split) или из события.</summary>
    public void Split(ObjectLink self)
    {
        if (CardTable.Find(self) is { } card)
            CardCrafting.Split(card);
    }

    /// <summary>Перевернуть: лицо ↔ рубашка.</summary>
    public void Flip(ObjectLink self) => CardTable.Flip(self);

    /// <summary>Забрать в руку.</summary>
    public void ToHand(ObjectLink self) => CardTable.ToHand(self);

    /// <summary>Положить на стол туда, где карта сейчас.</summary>
    public void ToTable(ObjectLink self) => CardTable.ToTable(self, self.Position);

    void Update(ObjectLink self, ref Transform transform, in Time time)
    {
        if (!CardTable.Ready)
            return;
        var pose = CardTable.PoseOf(Number);
        float step = 1 - MathF.Exp(-Speed * time.Delta);
        transform.Position = Vector3.Lerp(transform.Position, pose.Position, step);
        Angle += (pose.Angle - Angle) * step;
        transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Angle * MathF.PI / 180);
        float scale = transform.Scale.X + (pose.Scale - transform.Scale.X) * step;
        transform.Scale = new Vector3(scale, scale, 1);
        Show(self, pose);
    }

    /// <summary>Картинку, порядок и подсветку шлём, только когда они поменялись.</summary>
    private void Show(ObjectLink self, CardPose pose)
    {
        if (pose.Order != ShownOrder)
        {
            ShownOrder = pose.Order;
            self.SpriteRenderer.SortingOrder = pose.Order;
        }
        int side = pose.FaceUp ? 1 : 2;
        if (side != ShownSide)
        {
            ShownSide = side;
            self.SpriteRenderer.Sprite = pose.FaceUp ? Face : Back;
        }
        int glow = pose.Glow ? 1 : 2;
        if (glow != ShownGlow)
        {
            ShownGlow = glow;
            self.SpriteRenderer.Color = pose.Glow ? new Color(1f, .9f, .55f) : Color.white;
        }
    }
}
