using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// What clients say, by moment. A designer adds a line by adding a string - nothing else is needed.
    ///
    /// The host picks which line a client says and sends only its number, so everyone hears the same
    /// words; the text itself never travels. Two tokens are filled in when the line is shown:
    /// <c>{code}</c> - the code they came for, and <c>{count}</c> - how many returns they brought.
    ///
    /// Every line here is a placeholder (tech plan C30): GDD §05 has not decided the format, length or
    /// tone of replies yet. An empty list is allowed and simply means silence at that moment, except on
    /// arrival, where a client with nothing to say still states the code.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Customer Lines", fileName = "CustomerLinesConfig")]
    public sealed class CustomerLinesConfig : ScriptableObject
    {
        [Header("At the window")]
        [Tooltip("A client who came to collect has reached the window. Should contain {code}.")]
        public string[] arrived =
        {
            "Здравствуйте, мне {code}",
            "{code}, пожалуйста",
            "Добрый день! Заказ {code}"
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
