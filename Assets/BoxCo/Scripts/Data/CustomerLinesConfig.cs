using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// What clients say, by moment. A designer adds a line by adding a string - nothing else is needed.
    ///
    /// The host picks which line a client says and sends only its number, so everyone hears the same
    /// words; the text itself never travels. Two tokens are filled in when the line is shown:
    /// <c>{name}</c> - the name they came for, and <c>{count}</c> - how many returns they brought.
    ///
    /// Every line here is a placeholder (tech plan C30): GDD §05 has not decided the format, length or
    /// tone of replies yet. An empty list is allowed and simply means silence at that moment, except on
    /// arrival, where a client with nothing to say still states their name.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Customer Lines", fileName = "CustomerLinesConfig")]
    public sealed class CustomerLinesConfig : ScriptableObject
    {
        [Header("Recipients")]
        [Tooltip("Unique recipient names. Keep more entries than the maximum number of live parcels.")]
        public string[] recipientNames =
        {
            "Ольга К.",
            "Ольга М.",
            "Ольга С.",
            "Ольга П.",
            "Анна К.",
            "Анна М.",
            "Анна С.",
            "Анна П.",
            "Мария К.",
            "Мария М.",
            "Мария С.",
            "Мария П.",
            "Елена К.",
            "Елена М.",
            "Елена С.",
            "Елена П.",
            "Наталья К.",
            "Наталья М.",
            "Наталья С.",
            "Наталья П.",
            "Ирина К.",
            "Ирина М.",
            "Ирина С.",
            "Ирина П.",
            "Татьяна К.",
            "Татьяна М.",
            "Татьяна С.",
            "Татьяна П.",
            "Светлана К.",
            "Светлана М.",
            "Светлана С.",
            "Светлана П.",
            "Екатерина К.",
            "Екатерина М.",
            "Екатерина С.",
            "Екатерина П.",
            "Анастасия К.",
            "Анастасия М.",
            "Анастасия С.",
            "Анастасия П.",
            "Дарья К.",
            "Дарья М.",
            "Дарья С.",
            "Дарья П.",
            "Юлия К.",
            "Юлия М.",
            "Юлия С.",
            "Юлия П.",
            "Ксения К.",
            "Ксения М.",
            "Ксения С.",
            "Ксения П.",
            "Вера К.",
            "Вера М.",
            "Вера С.",
            "Вера П.",
            "Надежда К.",
            "Надежда М.",
            "Надежда С.",
            "Надежда П.",
            "Любовь К.",
            "Любовь М.",
            "Любовь С.",
            "Любовь П.",
            "Полина К.",
            "Полина М.",
            "Полина С.",
            "Полина П.",
            "Алина К.",
            "Алина М.",
            "Алина С.",
            "Алина П.",
            "Виктория К.",
            "Виктория М.",
            "Виктория С.",
            "Виктория П.",
            "София К.",
            "София М.",
            "София С.",
            "София П.",
            "Михаил К.",
            "Михаил М.",
            "Михаил С.",
            "Михаил П.",
            "Александр К.",
            "Александр М.",
            "Александр С.",
            "Александр П.",
            "Дмитрий К.",
            "Дмитрий М.",
            "Дмитрий С.",
            "Дмитрий П.",
            "Алексей К.",
            "Алексей М.",
            "Алексей С.",
            "Алексей П.",
            "Сергей К.",
            "Сергей М.",
            "Сергей С.",
            "Сергей П.",
            "Андрей К.",
            "Андрей М.",
            "Андрей С.",
            "Андрей П.",
            "Иван К.",
            "Иван М.",
            "Иван С.",
            "Иван П.",
            "Павел К.",
            "Павел М.",
            "Павел С.",
            "Павел П.",
            "Николай К.",
            "Николай М.",
            "Николай С.",
            "Николай П.",
            "Владимир К.",
            "Владимир М.",
            "Владимир С.",
            "Владимир П.",
            "Егор К.",
            "Егор М.",
            "Егор С.",
            "Егор П.",
            "Максим К.",
            "Максим М.",
            "Максим С.",
            "Максим П.",
            "Артём К.",
            "Артём М.",
            "Артём С.",
            "Артём П.",
            "Денис К.",
            "Денис М.",
            "Денис С.",
            "Денис П.",
            "Роман К.",
            "Роман М.",
            "Роман С.",
            "Роман П.",
            "Кирилл К.",
            "Кирилл М.",
            "Кирилл С.",
            "Кирилл П.",
            "Фёдор К.",
            "Фёдор М.",
            "Фёдор С.",
            "Фёдор П.",
            "Георгий К.",
            "Георгий М.",
            "Георгий С.",
            "Георгий П.",
            "Тимур К.",
            "Тимур М.",
            "Тимур С.",
            "Тимур П.",
            "Борис К.",
            "Борис М.",
            "Борис С.",
            "Борис П.",
        };

        public string RecipientName(int index) =>
            recipientNames != null && index >= 0 && index < recipientNames.Length
                ? recipientNames[index]
                : string.Empty;

        [Header("At the window")]
        [Tooltip("A client who came to collect has reached the window. Should contain {name}.")]
        public string[] arrived =
        {
            "Здравствуйте, мне на имя {name}",
            "Посылка на имя {name}, пожалуйста",
            "Добрый день! Я {name}, за посылкой"
        };

        [Tooltip("A client bringing returns has reached the window. May contain {count}.")]
        public string[] arrivedWithReturns =
        {
            "Возврат, {count} шт.",
            "Хочу сдать обратно. {count} шт."
        };

        [Tooltip("A client sending a parcel of their own has reached the window. May contain {count}.")]
        public string[] arrivedWithShipment =
        {
            "Хочу отправить посылку",
            "Примите на отправку, пожалуйста"
        };

        [Header("Walking to the cabin with the box")]
        public string[] handedOver =
        {
            "Спасибо, сейчас примерю",
            "О, моя!"
        };

        [Tooltip("The box they were given is damp or crushed.")]
        public string[] handedOverSpoiled =
        {
            "Она же мятая...",
            "Почему она мокрая?"
        };

        [Header("Walking out")]
        [Tooltip("Came out of the cabin and keeps it.")]
        public string[] kept =
        {
            "Беру, всё подошло",
            "Отлично, спасибо!"
        };

        [Tooltip("Came out of the cabin and left the box on the counter.")]
        public string[] declined =
        {
            "Не подошло, оставлю",
            "Нет, это не то"
        };

        [Tooltip("The crew refused them - or sent a client with returns away.")]
        public string[] refused =
        {
            "Ну и ладно",
            "Зайду в другой пункт"
        };

        [Tooltip("A client with returns or a shipment saw all of it taken off the counter.")]
        public string[] returnsTaken =
        {
            "Всё, спасибо",
            "Хорошего дня"
        };
    }
}
