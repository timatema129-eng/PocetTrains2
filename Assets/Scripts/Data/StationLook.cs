using System;
using System.Collections.Generic;
using UnityEngine;

namespace TrainManager.Data
{
    /// <summary>
    /// Какая достопримечательность видна за вокзалом в виде сбоку.
    /// Пока рисуется простыми фигурами (TripView), потом заменяется картинкой (CityLandmark.sprite).
    /// </summary>
    public enum LandmarkKind
    {
        None,
        LatticeTower,   // Эйфелева башня
        ClockTower,     // часовая башня (Лондон)
        KremlinTowers,  // кремлёвские башни (Москва)
        Colosseum,      // Колизей (Рим)
        Gate,           // ворота с колоннами (Берлин)
        Windmills,      // мельницы (Амстердам)
        Temple,         // храм с колоннами (Афины)
        Mosque,         // купол и минареты (Стамбул)
        Pyramids,       // пирамиды (Каир)
        TableMountain,  // столовая гора (Кейптаун)
        NeedleTower,    // небоскрёб-игла (Дубай)
        DomePalace,     // дворец с куполом (Дели)
        Pagoda,         // пагода (Пекин)
        Skyscrapers,    // небоскрёбы (Шанхай, Гонконг, Чикаго)
        Volcano,        // гора со снежной шапкой (Токио)
        OperaSails,     // опера-«паруса» (Сидней)
        Statue,         // статуя с факелом (Нью-Йорк)
        RedBridge,      // красный подвесной мост (Сан-Франциско)
        TvTower,        // телебашня (Сиэтл, Торонто)
        StepPyramid,    // ступенчатая пирамида (Мехико)
        StatueOnHill    // статуя на горе (Рио)
    }

    /// <summary>
    /// Облик вокзала и городской застройки для группы городов (по региону или списку городов).
    /// Только картинка, на логику не влияет. Выбирается как локация: сначала cityIds, потом regionIds.
    /// </summary>
    [Serializable]
    public class StationStyle
    {
        public string styleId;
        public string displayName;
        public Color buildingColor = new Color(0.72f, 0.45f, 0.35f);
        public Color roofColor = new Color(0.45f, 0.22f, 0.18f);
        public Color skylineColor = new Color(0.55f, 0.58f, 0.68f);
        public Color platformColor = new Color(0.55f, 0.55f, 0.55f);
        [Tooltip("Высота домов на заднем плане, мин–макс (пиксели)")]
        public Vector2 skylineHeight = new Vector2(60f, 140f);
        [Tooltip("Крыша вокзала: треугольная или купол")]
        public bool domedRoof;
        [Tooltip("Картинка вокзала. Пусто — фигуры цвета buildingColor/roofColor")]
        public Sprite stationSprite;
        [Tooltip("Картинка застройки на заднем плане. Пусто — прямоугольники цвета skylineColor")]
        public Sprite skylineSprite;
        [Tooltip("Города с этим обликом (важнее регионов)")]
        public List<string> cityIds = new List<string>();
        [Tooltip("Регионы с этим обликом по умолчанию")]
        public List<string> regionIds = new List<string>();
    }

    /// <summary>Достопримечательность города: видна за вокзалом, когда поезд стоит на станции.</summary>
    [Serializable]
    public class CityLandmark
    {
        public string cityId;
        public string displayName;
        public LandmarkKind kind = LandmarkKind.None;
        public Color color = new Color(0.35f, 0.33f, 0.38f);
        [Tooltip("Картинка достопримечательности. Пусто — простые фигуры по kind")]
        public Sprite sprite;
    }
}
