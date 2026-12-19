using System.Numerics;
using PG;

/// <summary>Правила стола: где колода и рука, докуда рука. Стоит на объекте Table, думает раз в кадр.</summary>
public partial struct CardTableRules : IComponent
{
    public Vector2 DeckPlace = new Vector2(-6.2f, 1.6f);     // где лежит колода
    public float HandY = -3.3f;                              // высота руки
    public float HandWidth = 6f;                             // ширина веера, метров
    public float FanDegrees = 14f;                           // наклон крайних карт веера
    public float PlayLine = -1.4f;                           // отпустила карту выше — она остаётся на столе
    public float Lift = .5f;                                 // насколько карта в руке поднимается под курсором
    public float HoverScale = 1.12f;                         // насколько она крупнее под курсором и в руке у мыши
    public bool Board;                                       // карты со связями: руки нет, карты лежат, где бросили
    public ObjectLink Token;                                 // фишка, которая ходит по связям Edge
    public ObjectLink TokenStart;                            // карта, с которой фишка начинает
    public PrefabLink[] Recipes;                             // что можно собрать стопкой: префабы карт-итогов (их Parts — рецепт)
    public GameEvent OnCrafted;                              // собрали: методу достанется новая карта

    void Update(in Time time)
    {
        CardTable.Think(this, time.Total);
    }
}
