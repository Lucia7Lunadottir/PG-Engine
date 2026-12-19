namespace PG;

/// <summary>
/// «Диалог» — разговор с выбором ответов (файл .pgdialogue, вкладка «Граф»). Реплики идут по проводам от «Начала»;
/// «Выбор» показывает игроку ответы, каждый ответ ведёт дальше по своему проводу. Флаги сюжета (<see cref="Story"/>)
/// можно ставить и проверять, события — звать методы скриптов. Играет <see cref="Conversation"/>: начать разговор —
/// компонент <see cref="Talk"/> на собеседнике, показать — окно «＋ → Интерфейс → Окно диалога». Справка — docs/DIALOGUES.md.
/// </summary>
[GraphKind("Диалог", File = "pgdialogue")]
public sealed class DialogueGraph : NodeGraph
{
    [Node("Группа", Look = "group", Label = [nameof(Name)], Tip = "Вложенный граф: двойной щелчок — открыть, G — собрать выделенное")]
    public sealed class Group : GraphNode
    {
        public string Name = "";
    }

    [Node("Начало", Tip = "С чего начинается разговор")]
    public sealed class Start : GraphNode
    {
        [Output] public Flow Next;
    }

    [Node("Реплика", Tip = "Кто-то говорит; игрок жмёт «Дальше»", Label = [nameof(Speaker)])]
    public sealed class Line : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;

        /// <summary>Кто говорит — имя над репликой. Пусто — имя собеседника (объекта с Talk).</summary>
        public string Speaker = "";

        /// <summary>Что говорит: ключ из таблицы переводов или сам текст.</summary>
        [Kind("text_key")]
        public string Text = "";
    }

    [Node("Выбор", Tip = "Игрок выбирает ответ: провода — к узлам «Ответ», сверху вниз")]
    public sealed class Choice : GraphNode
    {
        [Input] public Flow In;

        /// <summary>Ответы на выбор. Порядок — по месту на поле: сверху вниз.</summary>
        [Output(Many = true)] public Flow Answers;
    }

    [Node("Ответ", Tip = "Один ответ игрока; дальше — по проводу", Label = [nameof(OnlyIf)])]
    public sealed class Answer : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;

        /// <summary>Текст ответа: ключ из таблицы переводов или сам текст.</summary>
        [Kind("text_key")]
        public string Text = "";

        /// <summary>Показывать ответ, только если этот флаг сюжета стоит. Пусто — всегда.</summary>
        public string OnlyIf = "";
    }

    [Node("Условие", Tip = "Стоит ли флаг сюжета: дальше по «Да» или «Нет»", Label = [nameof(Flag)])]
    public sealed class Condition : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Yes;
        [Output] public Flow No;

        /// <summary>Имя флага сюжета.</summary>
        public string Flag = "";
    }

    [Node("Поставить флаг", Tip = "Запомнить, что случилось: флаги видят все диалоги и код", Label = [nameof(Flag)])]
    public sealed class SetFlag : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;

        /// <summary>Имя флага сюжета.</summary>
        public string Flag = "";

        /// <summary>Поставить или снять.</summary>
        public bool Value = true;
    }

    [Node("Событие", Tip = "Позвать метод скриптов собеседника и сказать его «Поведению»", Label = [nameof(Name)])]
    public sealed class Event : GraphNode
    {
        [Input] public Flow In;
        [Output] public Flow Next;

        /// <summary>
        /// Имя события. Зовёт <c>public void Имя(ObjectLink self)</c> у скриптов собеседника, приходит переходам
        /// «Событие» его «Поведения» и в <see cref="Dialogues.EventRaised"/>.
        /// </summary>
        public string Name = "";
    }

    [Node("Другой диалог", Tip = "Продолжить разговор с «Начала» другого файла")]
    public sealed class Jump : GraphNode
    {
        [Input] public Flow In;

        /// <summary>Какой диалог продолжить.</summary>
        public GraphLink<DialogueGraph> Dialogue;
    }

    [Node("Конец", Tip = "Разговор закончен")]
    public sealed class End : GraphNode
    {
        [Input] public Flow In;
    }
}
