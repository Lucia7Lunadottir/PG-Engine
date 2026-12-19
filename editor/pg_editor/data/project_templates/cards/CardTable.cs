using System;
using System.Collections.Generic;
using System.Numerics;
using PG;

/// <summary>Где лежит карта.</summary>
public enum CardPlace
{
    Deck,
    Hand,
    Table,
}

/// <summary>
/// Куда карте прийти и как выглядеть. Решает стол, карта сама идёт туда (Card.Update).
/// Order — SortingOrder: колода 0…, стол 200…, рука 1000…, под курсором 2900, в руке у мыши 3000.
/// </summary>
public readonly record struct CardPose(Vector3 Position, float Angle, float Scale, int Order, bool FaceUp, bool Glow);

/// <summary>Одна карта глазами стола.</summary>
public sealed class CardState
{
    public ObjectLink Link;
    public string Kind = "";            // для рецептов: «Window»
    public CardPlace Place;
    public Vector2 Size;
    public Vector3 Rest;                // где лежит на столе
    public int Order;                   // кто сверху на столе
    public int Pile;                    // стопка для крафта; 0 — ни в какой
    public bool FaceUp;
    public bool Gone;                   // разобрали, собрали во что-то или удалили
    public CardPose Pose;

    public Vector3 Position => Link.Position;

    public Card Data => Link.Get<Card>();
}

/// <summary>
/// Стол: кто где лежит, что под курсором, что взяли. Думает один раз за кадр (CardTableRules.Update),
/// а карты только читают свой CardPose — так каждый объект меняет только себя.
/// Разобрать и собрать (крафт) — CardCrafting.
/// </summary>
public static class CardTable
{
    private const float DoubleClickSeconds = .4f;
    private static readonly object gate = new();
    private static readonly List<CardState> cards = new();
    private static readonly List<CardState> hand = new();       // слева направо
    private static readonly List<(ObjectLink Link, Vector3 Target)> coming = new();     // части и итоги крафта: где им лечь
    private static World? world;                                 // новая игра — стол заново
    private static CardState? held;
    private static CardState? hovered;
    private static CardState? lastClicked;
    private static float lastClickTime;
    private static Vector2 grab;
    private static Vector2 pressedAt;
    private static bool wasDown;
    private static int top = 200;
    private static int piles;

    /// <summary>Где стоит фишка (карта со связями).</summary>
    public static CardState? TokenAt { get; private set; }

    /// <summary>Положение фишки: над её картой.</summary>
    public static Vector3 TokenPlace => TokenAt is { } at ? at.Position + new Vector3(0, .55f, 0) : Vector3.Zero;

    /// <summary>Карту щёлкнули (нажали и отпустили, не таща). Пусто — не щёлкали в этом кадре.</summary>
    public static CardState? Clicked { get; private set; }

    public static bool Ready => world == World.Current && cards.Count > 0;

    /// <summary>Все карты на столе, в руке и в колоде (без ушедших).</summary>
    public static IEnumerable<CardState> All
    {
        get
        {
            foreach (var card in cards)
                if (!card.Gone)
                    yield return card;
        }
    }

    /// <summary>Карта пришла к столу (Card.Start). Возвращает её номер.</summary>
    public static int Join(ObjectLink card, Vector3 position, Vector2 size, string startsIn, string kind)
    {
        lock (gate)
        {
            Fresh();
            var state = new CardState
            {
                Link = card,
                Kind = kind,
                Place = Enum.TryParse<CardPlace>(startsIn, out var place) ? place : CardPlace.Hand,
                Size = size,
                Rest = position,
                Order = ++top,
            };
            int index = coming.FindIndex(wait => wait.Link.Is(card));
            if (index >= 0)                                      // часть разобранной карты или итог крафта
            {
                (state.Place, state.Rest) = (CardPlace.Table, coming[index].Target);
                coming.RemoveAt(index);
            }
            state.FaceUp = state.Place != CardPlace.Deck;
            state.Pose = new CardPose(position, 0, 1, state.Order, state.FaceUp, false);
            cards.Add(state);
            if (state.Place == CardPlace.Hand)
                hand.Add(state);
            return cards.Count - 1;
        }
    }

    public static CardPose PoseOf(int number) => number >= 0 && number < cards.Count ? cards[number].Pose : default;

    public static CardState? Find(ObjectLink card) => cards.Find(state => !state.Gone && state.Link.Is(card));

    /// <summary>Раз в кадр: мышь, потом места всех карт.</summary>
    public static void Think(in CardTableRules rules, float now)
    {
        if (!Ready)
            return;
        Clicked = null;
        foreach (var card in cards)                              // удалили из «Логики» или кодом — забыть
            if (!card.Gone && !card.Link.Exists)
                Leave(card);
        var mouse = Pointer.Flat;
        bool down = Pointer.Down;
        bool pressed = down && !wasDown;
        bool released = !down && wasDown;
        wasDown = down;
        hovered = held ?? TopUnder(mouse, null);
        if (pressed && hovered is { } chosen)
            Press(chosen, mouse);
        if (released && held is { } dropped)
            Release(dropped, mouse, rules, now);
        if (rules.Board)
            MoveToken(rules);
        Lay(mouse, rules);
    }

    /// <summary>Положить новую карту из префаба: появится в from и ляжет на стол в rest.</summary>
    public static ObjectLink Place(PrefabLink prefab, Vector3 from, Vector3 rest)
    {
        var made = prefab.Instantiate(from);
        coming.Add((made, rest));
        return made;
    }

    /// <summary>Карта ушла со стола насовсем (разобрали, собрали, удалили).</summary>
    public static void Leave(CardState card)
    {
        card.Gone = true;
        hand.Remove(card);
        if (held == card)
            held = null;
        if (hovered == card)
            hovered = null;
    }

    public static void Flip(ObjectLink card)
    {
        if (Find(card) is { } state)
            state.FaceUp = !state.FaceUp;
    }

    public static void ToHand(ObjectLink card)
    {
        if (Find(card) is not { } state || state.Place == CardPlace.Hand)
            return;
        (state.Place, state.FaceUp, state.Pile) = (CardPlace.Hand, true, 0);
        hand.Add(state);
    }

    public static void ToTable(ObjectLink card, Vector3 place)
    {
        if (Find(card) is not { } state)
            return;
        hand.Remove(state);
        (state.Place, state.Rest, state.FaceUp, state.Order, state.Pile) = (CardPlace.Table, place, true, ++top, 0);
    }

    private static void Fresh()
    {
        if (world == World.Current)
            return;
        world = World.Current;
        cards.Clear();
        hand.Clear();
        coming.Clear();
        Roads.Forget();
        CardCrafting.Forget();
        (held, hovered, lastClicked, TokenAt, Clicked, wasDown, top, piles) = (null, null, null, null, null, false, 200, 0);
    }

    private static void Press(CardState card, Vector2 mouse)
    {
        pressedAt = mouse;
        if (card.Place == CardPlace.Deck)
        {
            Draw(card);
            return;
        }
        held = card;
        grab = new Vector2(card.Position.X, card.Position.Y) - mouse;
        card.Order = ++top;
    }

    /// <summary>Верхняя карта колоды уходит в руку лицом вверх.</summary>
    private static void Draw(CardState card)
    {
        if (card != DeckTop())
            return;
        card.Place = CardPlace.Hand;
        card.FaceUp = true;
        hand.Add(card);
    }

    private static void Release(CardState card, Vector2 mouse, in CardTableRules rules, float now)
    {
        held = null;
        if ((mouse - pressedAt).Length() < .15f)
        {
            Click(card, now);
            return;
        }
        hand.Remove(card);
        card.Pile = 0;
        var place = mouse + grab;
        if (TopUnder(mouse, card) is { Place: CardPlace.Table } target)
        {
            DropOnto(card, target, rules);
            return;
        }
        if (rules.Board || mouse.Y > rules.PlayLine)
        {
            card.Place = CardPlace.Table;
            card.Rest = new Vector3(place, 0);
            card.Data.OnPlayed.Invoke();
            return;
        }
        card.Place = CardPlace.Hand;
        int slot = 0;                                   // в руку — туда, где отпустили: так руку и перекладывают
        while (slot < hand.Count && hand[slot].Position.X < place.X)
            slot++;
        hand.Insert(slot, card);
    }

    /// <summary>Щелчок; второй щелчок по той же карте быстро — разобрать её (если у неё есть Parts и это разрешено).</summary>
    private static void Click(CardState card, float now)
    {
        Clicked = card;
        card.Data.OnClicked.Invoke();
        bool twice = lastClicked == card && now - lastClickTime < DoubleClickSeconds;
        (lastClicked, lastClickTime) = (twice ? null : card, now);
        if (twice && card.Data.SplitOnDoubleClick)
            CardCrafting.Split(card);
    }

    /// <summary>Бросили карту на карту на столе: стопка (крафт) и событие «на кого».</summary>
    private static void DropOnto(CardState card, CardState target, in CardTableRules rules)
    {
        if (target.Pile == 0)
            target.Pile = ++piles;
        (card.Place, card.Pile, card.Order) = (CardPlace.Table, target.Pile, ++top);
        card.Rest = target.Rest + new Vector3(.25f, -.3f, 0) * CountPile(target.Pile);
        card.Data.OnDroppedOnCard.Invoke(target.Link);
        CardCrafting.TryCraft(target.Pile, rules);
    }

    private static int CountPile(int pile)
    {
        int count = 0;
        foreach (var card in All)
            if (card.Pile == pile)
                count++;
        return count - 1;
    }

    /// <summary>Фишка идёт на щёлкнутую карту, если до неё есть связь Edge.</summary>
    private static void MoveToken(in CardTableRules rules)
    {
        var start = rules.TokenStart;
        TokenAt ??= cards.Find(card => card.Link.Is(start));
        if (Clicked is { } target && TokenAt is { } at && Roads.Link(at.Link, target.Link))
            TokenAt = target;
    }

    private static void Lay(Vector2 mouse, in CardTableRules rules)
    {
        int deckIndex = 0;
        foreach (var card in All)
        {
            if (card == held)
                card.Pose = new CardPose(new Vector3(mouse + grab, 0), 0, rules.HoverScale, 3000, card.FaceUp, false);
            else if (card.Place == CardPlace.Deck)
                card.Pose = new CardPose(new Vector3(rules.DeckPlace + new Vector2(.03f, -.03f) * deckIndex, 0), 0, 1, deckIndex++, false, false);
            else if (card.Place == CardPlace.Table)
                card.Pose = new CardPose(card.Rest, 0, card == hovered ? 1.04f : 1, card.Order, card.FaceUp, Reachable(card, rules));
        }
        for (int index = 0; index < hand.Count; index++)
            if (hand[index] != held)
                hand[index].Pose = InHand(hand[index], index, rules);
    }

    /// <summary>Веер: карты дугой, крайние ниже и наклонены; под курсором — поднята и крупнее.</summary>
    private static CardPose InHand(CardState card, int index, in CardTableRules rules)
    {
        float middle = (hand.Count - 1) / 2f;
        float from = index - middle;
        float gap = hand.Count > 1 ? MathF.Min(rules.HandWidth / (hand.Count - 1), 1.25f) : 0;
        float spread = hand.Count > 1 ? rules.FanDegrees / middle : 0;
        var place = new Vector3(from * gap, rules.HandY - from * from * .06f, 0);
        if (card == hovered)
            return new CardPose(place + new Vector3(0, rules.Lift, 0), 0, rules.HoverScale, 2900, true, false);
        return new CardPose(place, -from * spread / 2, 1, 1000 + index, true, false);
    }

    private static bool Reachable(CardState card, in CardTableRules rules) =>
        rules.Board && TokenAt is { } at && card != at && Roads.Link(at.Link, card.Link);

    private static CardState? DeckTop()
    {
        CardState? last = null;
        foreach (var card in All)
            if (card.Place == CardPlace.Deck)
                last = card;
        return last;
    }

    /// <summary>Верхняя карта под точкой, кроме skip: повёрнутый прямоугольник каждой, кто сверху — по месту в раскладке.</summary>
    private static CardState? TopUnder(Vector2 point, CardState? skip)
    {
        CardState? found = null;
        foreach (var card in All)
            if (card != skip && Contains(card, point) && (found is null || card.Pose.Order > found.Pose.Order))
                found = card;
        return found;
    }

    private static bool Contains(CardState card, Vector2 point)
    {
        var offset = point - new Vector2(card.Position.X, card.Position.Y);
        float turn = -card.Pose.Angle * MathF.PI / 180;
        var local = new Vector2(offset.X * MathF.Cos(turn) - offset.Y * MathF.Sin(turn), offset.X * MathF.Sin(turn) + offset.Y * MathF.Cos(turn));
        var half = card.Size * card.Pose.Scale / 2;
        return MathF.Abs(local.X) <= half.X && MathF.Abs(local.Y) <= half.Y;
    }
}
