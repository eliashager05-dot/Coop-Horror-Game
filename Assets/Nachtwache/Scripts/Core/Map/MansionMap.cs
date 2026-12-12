// AUTO-PORTED from the original map data. Edit freely – validated by MapTests.
using System.Collections.Generic;

namespace Nachtwache.Core.Map
{
    /// <summary>MAP: "Anwesen Wolfsgrund" – the first level (3 storeys).</summary>
    public static class MansionMap
    {
        public static MapDef Create()
        {
            var def = new MapDef
            {
                Id = "mansion",
                Name = "Anwesen Wolfsgrund",
                Width = 44,
                Depth = 32,
                Storeys = new[]
                {
                    new StoreyDef
                    {
                        Name = "Keller",
                        Rows = new[]
                        {
                            "############################################",
                            "#........#.......#.............####........#",
                            "#........#.......#.............####........#",
                            "#........#.......#.............####........#",
                            "#........#.......#.............####........#",
                            "#........#.......#.............####........#",
                            "#........#.......#.............####........#",
                            "#........#.......#.............####........#",
                            "#........#.......#.............####........#",
                            "####D########D######D#######D######........#",
                            "#.................................#........#",
                            "#.................................D........#",
                            "#.................................#........#",
                            "#S###########1###########S###.#####........#",
                            "#S##.................####S###.#####........#",
                            "#S##.................####S###D########D#####",
                            "#S##.................####S#..............###",
                            "#S##.................####S#..............###",
                            "####.................######..............###",
                            "####.................######..............###",
                            "####.................######..............###",
                            "####.................######..............###",
                            "####.................######..............###",
                            "####.................######..............###",
                            "####.................######..............###",
                            "###########################..............###",
                            "###########################..............###",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                        },
                    },
                    new StoreyDef
                    {
                        Name = "Erdgeschoss",
                        Rows = new[]
                        {
                            "############################################",
                            "#............#......#.........#............#",
                            "#............#......#.........#............#",
                            "#............4......#.........D............#",
                            "#............#......#.........#............#",
                            "#............#......#.........#............#",
                            "#............############D#####............#",
                            "#............#................#............#",
                            "#............3................D............#",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#####################..#############D#######",
                            "###..........#..###.....###...#............#",
                            "#S#..........#..#S#.....#S#...#............#",
                            "#S#..........#..#S#.....#S#...#............#",
                            "#S#..........D..#S#.....#S#...#............#",
                            "#S#..........#..#S#.....#S#...D............#",
                            "#S#..........#..#S#.....#S#...#............#",
                            "#.5..........#..#2#.....#1#...#............#",
                            "###..........#................#............#",
                            "######D############......###########D#######",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#............D................D............#",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#............#................#............#",
                            "#####################EE#####################",
                        },
                    },
                    new StoreyDef
                    {
                        Name = "Dachboden",
                        Rows = new[]
                        {
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "##.........#...................#..........##",
                            "##.........#...................#..........##",
                            "##.........#...................#..........##",
                            "##.........#...................#..........##",
                            "##.........D...................D..........##",
                            "##.........#...................#..........##",
                            "##.........#...................#..........##",
                            "##.........#...................#..........##",
                            "##.........#....#.#............#..........##",
                            "#################S####D#####################",
                            "#################S#..........###############",
                            "#################S#..........###############",
                            "#################S#..........###############",
                            "#################S#..........###############",
                            "###################..........###############",
                            "###################..........###############",
                            "###################..........###############",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                            "############################################",
                        },
                    },
                },
                Stairs = new[]
                {
                    new StairDef { Id = "stair_attic", Name = "Dachbodentreppe", X0 = 17, X1 = 17, Z0 = 13, Z1 = 17, Lower = 1, Upper = 2, LowAtMinZ = false },
                    new StairDef { Id = "stair_cellar", Name = "Kellertreppe", X0 = 25, X1 = 25, Z0 = 13, Z1 = 17, Lower = 0, Upper = 1, LowAtMinZ = true },
                    new StairDef { Id = "stair_hidden", Name = "Geheimtreppe", X0 = 1, X1 = 1, Z0 = 13, Z1 = 17, Lower = 0, Upper = 1, LowAtMinZ = true },
                },
                Rooms = new[]
                {
                    new RoomDef { Id = "bibliothek", Name = "Bibliothek", Storey = 1, Rects = new[] { new[] { 1, 1, 12, 10 } }, Theme = "library", Area = "library" },
                    new RoomDef { Id = "geheimkammer", Name = "Geheimkammer", Storey = 1, Rects = new[] { new[] { 14, 1, 19, 5 } }, Theme = "hidden", Area = "secret" },
                    new RoomDef { Id = "speisekammer", Name = "Speisekammer", Storey = 1, Rects = new[] { new[] { 21, 1, 29, 5 } }, Theme = "pantry", Area = "base" },
                    new RoomDef { Id = "nordflur", Name = "Nordflur", Storey = 1, Rects = new[] { new[] { 14, 7, 29, 10 }, new[] { 21, 11, 22, 11 } }, Theme = "hall", Area = "base" },
                    new RoomDef { Id = "kueche", Name = "Küche", Storey = 1, Rects = new[] { new[] { 31, 1, 42, 10 } }, Theme = "kitchen", Area = "base" },
                    new RoomDef { Id = "wohnzimmer", Name = "Wohnzimmer", Storey = 1, Rects = new[] { new[] { 3, 12, 12, 19 } }, Theme = "living", Area = "base" },
                    new RoomDef { Id = "treppenhalle", Name = "Treppenhalle", Storey = 1, Rects = new[] { new[] { 14, 12, 29, 19 }, new[] { 19, 20, 24, 20 } }, Theme = "hall", Area = "base" },
                    new RoomDef { Id = "schlafzimmer", Name = "Schlafzimmer", Storey = 1, Rects = new[] { new[] { 31, 12, 42, 19 } }, Theme = "bedroom", Area = "base" },
                    new RoomDef { Id = "esszimmer", Name = "Esszimmer", Storey = 1, Rects = new[] { new[] { 1, 21, 12, 30 } }, Theme = "dining", Area = "base" },
                    new RoomDef { Id = "eingangshalle", Name = "Eingangshalle", Storey = 1, Rects = new[] { new[] { 14, 21, 29, 30 } }, Theme = "entrance", Area = "base" },
                    new RoomDef { Id = "gaestezimmer", Name = "Gästezimmer", Storey = 1, Rects = new[] { new[] { 31, 21, 42, 30 } }, Theme = "bedroom2", Area = "base" },
                    new RoomDef { Id = "geheimgang", Name = "Geheimgang", Storey = 1, Rects = new[] { new[] { 1, 18, 1, 18 } }, Theme = "passage", Area = "base" },
                    new RoomDef { Id = "kellergang", Name = "Kellergang", Storey = 0, Rects = new[] { new[] { 1, 10, 33, 12 } }, Theme = "cellar", Area = "cellar" },
                    new RoomDef { Id = "weinkeller", Name = "Weinkeller", Storey = 0, Rects = new[] { new[] { 1, 1, 8, 8 } }, Theme = "cellar", Area = "cellar" },
                    new RoomDef { Id = "heizungsraum", Name = "Heizungsraum", Storey = 0, Rects = new[] { new[] { 10, 1, 16, 8 } }, Theme = "cellar", Area = "cellar" },
                    new RoomDef { Id = "ritualkammer", Name = "Ritualkammer", Storey = 0, Rects = new[] { new[] { 18, 1, 30, 8 } }, Theme = "ritual", Area = "cellar" },
                    new RoomDef { Id = "lagerraum", Name = "Lagerraum", Storey = 0, Rects = new[] { new[] { 35, 1, 42, 14 } }, Theme = "cellar", Area = "cellar" },
                    new RoomDef { Id = "krypta", Name = "Krypta", Storey = 0, Rects = new[] { new[] { 4, 14, 20, 24 } }, Theme = "crypt", Area = "secret" },
                    new RoomDef { Id = "suedgang", Name = "Südgang", Storey = 0, Rects = new[] { new[] { 29, 13, 29, 14 } }, Theme = "cellar", Area = "cellar" },
                    new RoomDef { Id = "gewoelbe", Name = "Gewölbe", Storey = 0, Rects = new[] { new[] { 27, 16, 40, 26 } }, Theme = "crypt", Area = "cellar" },
                    new RoomDef { Id = "hauptboden", Name = "Dachboden", Storey = 2, Rects = new[] { new[] { 12, 4, 30, 12 } }, Theme = "attic", Area = "attic" },
                    new RoomDef { Id = "westkammer", Name = "Westkammer", Storey = 2, Rects = new[] { new[] { 2, 4, 10, 12 } }, Theme = "attic", Area = "attic" },
                    new RoomDef { Id = "ostkammer", Name = "Ostkammer", Storey = 2, Rects = new[] { new[] { 32, 4, 41, 12 } }, Theme = "attic", Area = "attic" },
                    new RoomDef { Id = "kinderkammer", Name = "Kinderkammer", Storey = 2, Rects = new[] { new[] { 19, 14, 28, 20 } }, Theme = "nursery", Area = "attic" },
                },
                Props = new[]
                {
                    new PropDef { Type = "bookshelf", Storey = 1, X = 1, Z = 1, W = 4, D = 1, Face = 's' },
                    new PropDef { Type = "bookshelf", Storey = 1, X = 7, Z = 1, W = 4, D = 1, Face = 's' },
                    new PropDef { Type = "bookshelf", Storey = 1, X = 1, Z = 3, W = 1, D = 3, Face = 'e' },
                    new PropDef { Type = "bookshelf", Storey = 1, X = 1, Z = 7, W = 1, D = 2, Face = 'e' },
                    new PropDef { Type = "bookshelf", Storey = 1, X = 12, Z = 5, W = 1, D = 2, Face = 'w' },
                    new PropDef { Type = "lectern", Storey = 1, X = 6, Z = 5, W = 1, D = 1, Face = 's', Id = "lectern" },
                    new PropDef { Type = "table", Storey = 1, X = 8, Z = 7, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "armchair", Storey = 1, X = 4, Z = 8, W = 1, D = 1, Face = 'e' },
                    new PropDef { Type = "clock", Storey = 1, X = 11, Z = 1, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "pedestal", Storey = 1, X = 17, Z = 2, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "crate", Storey = 1, X = 19, Z = 5, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "candles", Storey = 1, X = 15, Z = 1, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "shelf", Storey = 1, X = 21, Z = 1, W = 3, D = 1, Face = 's' },
                    new PropDef { Type = "shelf", Storey = 1, X = 26, Z = 1, W = 3, D = 1, Face = 's' },
                    new PropDef { Type = "barrel", Storey = 1, X = 21, Z = 5, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "barrel", Storey = 1, X = 22, Z = 5, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "bench", Storey = 1, X = 15, Z = 7, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "sidetable", Storey = 1, X = 28, Z = 7, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "counter", Storey = 1, X = 32, Z = 1, W = 5, D = 1, Face = 's' },
                    new PropDef { Type = "stove", Storey = 1, X = 39, Z = 1, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "table", Storey = 1, X = 35, Z = 5, W = 4, D = 2, Face = 's' },
                    new PropDef { Type = "cupboard", Storey = 1, X = 42, Z = 3, W = 1, D = 3, Face = 'w' },
                    new PropDef { Type = "fireplace", Storey = 1, X = 3, Z = 14, W = 1, D = 3, Face = 'e' },
                    new PropDef { Type = "sofa", Storey = 1, X = 7, Z = 14, W = 1, D = 3, Face = 'w' },
                    new PropDef { Type = "coffeetable", Storey = 1, X = 5, Z = 15, W = 1, D = 1, Face = 'e' },
                    new PropDef { Type = "rockingchair", Storey = 1, X = 10, Z = 13, W = 1, D = 1, Face = 's', Id = "rockingchair" },
                    new PropDef { Type = "piano", Storey = 1, X = 10, Z = 18, W = 2, D = 1, Face = 'n' },
                    new PropDef { Type = "wardrobe", Storey = 1, X = 14, Z = 19, W = 1, D = 1, Face = 'e', Hide = true },
                    new PropDef { Type = "sidetable", Storey = 1, X = 27, Z = 12, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "clock", Storey = 1, X = 29, Z = 12, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "bed", Storey = 1, X = 38, Z = 12, W = 2, D = 3, Face = 's' },
                    new PropDef { Type = "dresser", Storey = 1, X = 33, Z = 12, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "wardrobe", Storey = 1, X = 42, Z = 17, W = 1, D = 1, Face = 'w', Hide = true },
                    new PropDef { Type = "mirror", Storey = 1, X = 42, Z = 14, W = 1, D = 1, Face = 'w' },
                    new PropDef { Type = "table", Storey = 1, X = 4, Z = 24, W = 6, D = 2, Face = 's' },
                    new PropDef { Type = "cupboard", Storey = 1, X = 1, Z = 27, W = 1, D = 2, Face = 'e' },
                    new PropDef { Type = "wardrobe", Storey = 1, X = 12, Z = 30, W = 1, D = 1, Face = 'n', Hide = true },
                    new PropDef { Type = "sidetable", Storey = 1, X = 14, Z = 21, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "sidetable", Storey = 1, X = 29, Z = 21, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "bench", Storey = 1, X = 14, Z = 28, W = 1, D = 2, Face = 'e' },
                    new PropDef { Type = "statue", Storey = 1, X = 26, Z = 24, W = 1, D = 1, Face = 'w' },
                    new PropDef { Type = "bed", Storey = 1, X = 40, Z = 27, W = 2, D = 3, Face = 'n' },
                    new PropDef { Type = "wardrobe", Storey = 1, X = 42, Z = 22, W = 1, D = 1, Face = 'w', Hide = true },
                    new PropDef { Type = "desk", Storey = 1, X = 34, Z = 21, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "cradle", Storey = 1, X = 32, Z = 29, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "winerack", Storey = 0, X = 1, Z = 1, W = 1, D = 7, Face = 'e' },
                    new PropDef { Type = "winerack", Storey = 0, X = 8, Z = 1, W = 1, D = 6, Face = 'w' },
                    new PropDef { Type = "barrel", Storey = 0, X = 4, Z = 1, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "barrel", Storey = 0, X = 5, Z = 1, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "boiler", Storey = 0, X = 11, Z = 1, W = 3, D = 2, Face = 's' },
                    new PropDef { Type = "fusebox", Storey = 0, X = 16, Z = 4, W = 1, D = 1, Face = 'w', Id = "fusebox", Block = false },
                    new PropDef { Type = "altar", Storey = 0, X = 24, Z = 4, W = 1, D = 1, Face = 's', Id = "altar" },
                    new PropDef { Type = "crate", Storey = 0, X = 36, Z = 2, W = 2, D = 2, Face = 's' },
                    new PropDef { Type = "crate", Storey = 0, X = 40, Z = 6, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "shelf", Storey = 0, X = 42, Z = 8, W = 1, D = 4, Face = 'w' },
                    new PropDef { Type = "crate", Storey = 0, X = 37, Z = 12, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "wardrobe", Storey = 0, X = 35, Z = 1, W = 1, D = 1, Face = 's', Hide = true },
                    new PropDef { Type = "crate", Storey = 0, X = 16, Z = 12, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "barrel", Storey = 0, X = 31, Z = 10, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "sarcophagus", Storey = 0, X = 6, Z = 17, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "sarcophagus", Storey = 0, X = 6, Z = 21, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "sarcophagus", Storey = 0, X = 16, Z = 17, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "sarcophagus", Storey = 0, X = 16, Z = 21, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "pillar", Storey = 0, X = 10, Z = 19, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "pillar", Storey = 0, X = 15, Z = 19, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "pedestal", Storey = 0, X = 12, Z = 23, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "pillar", Storey = 0, X = 30, Z = 19, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "pillar", Storey = 0, X = 37, Z = 19, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "pillar", Storey = 0, X = 30, Z = 23, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "pillar", Storey = 0, X = 37, Z = 23, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "chest", Storey = 2, X = 21, Z = 4, W = 1, D = 1, Face = 's', Id = "chest" },
                    new PropDef { Type = "sheet", Storey = 2, X = 14, Z = 6, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "sheet", Storey = 2, X = 26, Z = 9, W = 2, D = 2, Face = 's' },
                    new PropDef { Type = "pillar", Storey = 2, X = 15, Z = 9, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "pillar", Storey = 2, X = 25, Z = 6, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "crate", Storey = 2, X = 29, Z = 11, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "lever", Storey = 2, X = 2, Z = 8, W = 1, D = 1, Face = 'e', Id = "lever_west", Block = false },
                    new PropDef { Type = "mannequin", Storey = 2, X = 5, Z = 5, W = 1, D = 1, Face = 's' },
                    new PropDef { Type = "crate", Storey = 2, X = 8, Z = 11, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "wardrobe", Storey = 2, X = 2, Z = 11, W = 1, D = 1, Face = 'e', Hide = true },
                    new PropDef { Type = "lever", Storey = 2, X = 41, Z = 8, W = 1, D = 1, Face = 'w', Id = "lever_east", Block = false },
                    new PropDef { Type = "sheet", Storey = 2, X = 34, Z = 5, W = 2, D = 1, Face = 's' },
                    new PropDef { Type = "crate", Storey = 2, X = 38, Z = 11, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "mirror", Storey = 2, X = 41, Z = 5, W = 1, D = 1, Face = 'w' },
                    new PropDef { Type = "crib", Storey = 2, X = 27, Z = 19, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "rockinghorse", Storey = 2, X = 21, Z = 19, W = 1, D = 1, Face = 'n' },
                    new PropDef { Type = "smallbed", Storey = 2, X = 26, Z = 14, W = 2, D = 1, Face = 's' },
                },
                Lamps = new[]
                {
                    new LampDef { Storey = 1, Room = "bibliothek", X = 6.5f, Z = 5.5f, Type = "chandelier" },
                    new LampDef { Storey = 1, Room = "wohnzimmer", X = 8f, Z = 15.5f, Type = "chandelier" },
                    new LampDef { Storey = 1, Room = "kueche", X = 36.5f, Z = 5.5f, Type = "hanging" },
                    new LampDef { Storey = 1, Room = "schlafzimmer", X = 36.5f, Z = 16f, Type = "hanging" },
                    new LampDef { Storey = 1, Room = "esszimmer", X = 6.5f, Z = 25f, Type = "chandelier" },
                    new LampDef { Storey = 1, Room = "eingangshalle", X = 21.5f, Z = 25.5f, Type = "chandelier" },
                    new LampDef { Storey = 1, Room = "gaestezimmer", X = 36.5f, Z = 25.5f, Type = "hanging" },
                    new LampDef { Storey = 1, Room = "treppenhalle", X = 21.5f, Z = 16f, Type = "chandelier" },
                    new LampDef { Storey = 1, Room = "nordflur", X = 17.5f, Z = 8.5f, Type = "hanging" },
                    new LampDef { Storey = 1, Room = "nordflur", X = 26.5f, Z = 8.5f, Type = "hanging" },
                    new LampDef { Storey = 1, Room = "speisekammer", X = 25f, Z = 3f, Type = "bulb" },
                    new LampDef { Storey = 1, Room = "geheimkammer", X = 15.5f, Z = 1.5f, Type = "candle" },
                    new LampDef { Storey = 0, Room = "kellergang", X = 6f, Z = 11f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "kellergang", X = 18f, Z = 11f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "kellergang", X = 29f, Z = 11f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "heizungsraum", X = 13f, Z = 5f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "weinkeller", X = 4.5f, Z = 4.5f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "lagerraum", X = 38.5f, Z = 7.5f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "krypta", X = 12.5f, Z = 19f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "gewoelbe", X = 33.5f, Z = 21f, Type = "bulb", Powered = false },
                    new LampDef { Storey = 0, Room = "ritualkammer", X = 24.5f, Z = 4.5f, Type = "ritual" },
                    new LampDef { Storey = 2, Room = "kinderkammer", X = 23.5f, Z = 17f, Type = "lantern" },
                },
                Spawn = new SpawnDef
                {
                    Storey = 1,
                    Yaw = 3.14159265f, // facing north (-Z) into the house
                    Points = new[]
                    {
                        new SpotDef { X = 20.5f, Z = 27.5f },
                        new SpotDef { X = 23.5f, Z = 27.5f },
                        new SpotDef { X = 20.5f, Z = 29f },
                        new SpotDef { X = 23.5f, Z = 29f },
                    },
                },
                EnemySpawn = new SpotDef { Storey = 0, X = 33.5f, Z = 24.5f },
                ItemSpots = new[]
                {
                    new SpotDef { Storey = 1, X = 5.5f, Z = 25f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 8.5f, Z = 24.8f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 11.5f, Z = 28.5f, H = 0f, Area = "base" },
                    new SpotDef { Storey = 1, X = 14.5f, Z = 21.5f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 29.5f, Z = 21.5f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 16.5f, Z = 22.5f, H = 0f, Area = "base" },
                    new SpotDef { Storey = 1, X = 5.5f, Z = 15.5f, H = 0.5f, Area = "base" },
                    new SpotDef { Storey = 1, X = 11f, Z = 18.5f, H = 1.15f, Area = "base" },
                    new SpotDef { Storey = 1, X = 11.5f, Z = 12.5f, H = 0f, Area = "base" },
                    new SpotDef { Storey = 1, X = 36f, Z = 5.6f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 38f, Z = 6.4f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 33.5f, Z = 1.5f, H = 0.95f, Area = "base" },
                    new SpotDef { Storey = 1, X = 22.5f, Z = 1.5f, H = 1f, Area = "base" },
                    new SpotDef { Storey = 1, X = 27.5f, Z = 1.5f, H = 1f, Area = "base" },
                    new SpotDef { Storey = 1, X = 33.5f, Z = 12.5f, H = 0.85f, Area = "base" },
                    new SpotDef { Storey = 1, X = 38.9f, Z = 14f, H = 0.55f, Area = "base" },
                    new SpotDef { Storey = 1, X = 34.6f, Z = 21.5f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 32.5f, Z = 27.5f, H = 0f, Area = "base" },
                    new SpotDef { Storey = 1, X = 28.5f, Z = 7.5f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 27.5f, Z = 12.5f, H = 0.8f, Area = "base" },
                    new SpotDef { Storey = 1, X = 9f, Z = 7.5f, H = 0.8f, Area = "library" },
                    new SpotDef { Storey = 1, X = 2.5f, Z = 9.5f, H = 0f, Area = "library" },
                    new SpotDef { Storey = 1, X = 11.5f, Z = 9.5f, H = 0f, Area = "library" },
                    new SpotDef { Storey = 0, X = 6.5f, Z = 6.5f, H = 0f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 4.5f, Z = 1.5f, H = 1f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 10.5f, Z = 7.5f, H = 0f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 37f, Z = 3f, H = 1f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 41.5f, Z = 13.5f, H = 0f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 39.5f, Z = 25.5f, H = 0f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 27.5f, Z = 25.5f, H = 0f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 32.5f, Z = 10.5f, H = 0f, Area = "cellar" },
                    new SpotDef { Storey = 0, X = 29.5f, Z = 1.5f, H = 0f, Area = "cellar" },
                    new SpotDef { Storey = 2, X = 3.5f, Z = 5.5f, H = 0f, Area = "attic" },
                    new SpotDef { Storey = 2, X = 9.5f, Z = 11.5f, H = 0f, Area = "attic" },
                    new SpotDef { Storey = 2, X = 40.5f, Z = 4.5f, H = 0f, Area = "attic" },
                    new SpotDef { Storey = 2, X = 33.5f, Z = 11.5f, H = 0f, Area = "attic" },
                    new SpotDef { Storey = 2, X = 13.5f, Z = 11.5f, H = 0f, Area = "attic" },
                    new SpotDef { Storey = 2, X = 29.5f, Z = 4.5f, H = 0f, Area = "attic" },
                    new SpotDef { Storey = 2, X = 19.5f, Z = 19.5f, H = 0f, Area = "attic" },
                    new SpotDef { Storey = 2, X = 27.5f, Z = 15.5f, H = 0f, Area = "attic" },
                },
                FixedItems = new[]
                {
                    new FixedItemDef { Type = "fragment_a", Storey = 1, X = 17.5f, Z = 2.5f, H = 1f },
                    new FixedItemDef { Type = "fragment_c", Storey = 0, X = 12.5f, Z = 23.5f, H = 1f },
                },
                FixedNotes = new[]
                {
                    new NoteDef
                    {
                        Id = "note_intro", Storey = 1, X = 17.5f, Z = 26.5f, H = 0f, Title = "Auftrag",
                        Text = "Anwesen Wolfsgrund, verlassen seit 1923.\n\nDie Familie verschwand in einer einzigen Nacht. Nachbarn berichten von Licht im Keller und einer großen, dürren Gestalt hinter den Fenstern.\n\nDokumentiert alles. Bleibt zusammen. Und wenn das Licht zu flackern beginnt – lauft.",
                    },
                    new NoteDef
                    {
                        Id = "note_ritual", Storey = 1, X = 3.5f, Z = 6.5f, H = 0f, Title = "Ritualbuch (Abschrift)",
                        Text = "Das Siegel, das den Hohlen band, ist in drei Stücke zerbrochen.\n\nEines ruht hinter den Büchern, deren Zeichen nur der Kundige kennt.\nEines schläft in der Truhe unter dem Dach.\nEines liegt in der Gruft, die nur mit Strom zu öffnen ist.\n\nLegt die Stücke auf den Altar im Keller und sprecht die Worte. Der Kreis muss besetzt bleiben, bis das Ritual vollendet ist – er wird kommen, um es zu verhindern.",
                    },
                    new NoteDef
                    {
                        Id = "note_fuse", Storey = 0, X = 15.5f, Z = 7.5f, H = 0f, Title = "Notiz des Hausmeisters",
                        Text = "Die Sicherung für das Gruftgitter ist wieder durchgebrannt. Habe die alte irgendwo im Haus liegen lassen.\nOhne Strom bleibt das Gitter zu und der ganze Keller ist stockdunkel.\n\n— H.",
                    },
                    new NoteDef
                    {
                        Id = "note_levers", Storey = 2, X = 22.5f, Z = 6f, H = 0f, Title = "Zettel an der Truhe",
                        Text = "Zwei Hebel, an den Enden des Dachbodens.\nSie müssen zugleich gezogen werden – ein Atemzug, nicht mehr.\n\nWer allein ist, muss rennen.",
                    },
                    new NoteDef
                    {
                        Id = "note_panel", Storey = 1, X = 4.5f, Z = 18.5f, H = 0f, Title = "Zerknitterter Zettel",
                        Text = "An der Westwand des Wohnzimmers zieht es. Hinter der Vertäfelung geht es hinab.\nWer flieht, sollte sie kennen.",
                    },
                    new NoteDef
                    {
                        Id = "note_creature", Storey = 1, X = 35.2f, Z = 1.5f, H = 0.95f, Title = "Tagebuch der Köchin",
                        Text = "Er hört alles. Wenn wir rennen, kommt er. Wenn wir die Lampen tragen, sieht er uns von weit her.\n\nDas Salz hält ihn kurz fern. Nur kurz.\n\nIn den Schränken hat er mich nicht gefunden.",
                    },
                },
                CaptureSpots = new[]
                {
                    new SpotDef { Storey = 0, X = 33.5f, Z = 21.5f },
                    new SpotDef { Storey = 2, X = 23.5f, Z = 17.5f },
                    new SpotDef { Storey = 0, X = 5f, Z = 5f },
                    new SpotDef { Storey = 1, X = 36.5f, Z = 24.5f },
                    new SpotDef { Storey = 1, X = 3.5f, Z = 28.5f },
                    new SpotDef { Storey = 1, X = 40.5f, Z = 8.5f },
                },
                Exit = new ExitDef { Storey = 1, Cells = new[] { new[] { 21, 31 }, new[] { 22, 31 } } },
                MusicBoxSpots = new[]
                {
                    new SpotDef { Storey = 2, X = 27.5f, Z = 19.5f, H = 0.8f },
                    new SpotDef { Storey = 1, X = 32.5f, Z = 29.5f, H = 0.6f },
                },
            };

            def.SpecialDoors[0] = new Dictionary<char, DoorDef>
            {
                ['1'] = new DoorDef { Name = "Eisengitter", Lock = "power", Style = "gate", LockedHint = "Das Gitter ist elektrisch verriegelt. Kein Strom." },
            };
            def.SpecialDoors[1] = new Dictionary<char, DoorDef>
            {
                ['1'] = new DoorDef { Name = "Kellertür", Lock = "key_cellar", LockedHint = "Verschlossen. Ein schwerer Eisenschlüssel wäre nötig." },
                ['2'] = new DoorDef { Name = "Dachbodentür", Lock = "key_attic", LockedHint = "Verschlossen. Das Schloss ist verrostet." },
                ['3'] = new DoorDef { Name = "Bibliothekstür", Lock = "key_library", LockedHint = "Verschlossen. Auf dem Messingschild steht „Bibliothek“." },
                ['4'] = new DoorDef { Name = "Bücherregal", Lock = "puzzle_symbols", Style = "bookshelf", Secret = true, LockedHint = "Ein schweres Bücherregal. Es wirkt seltsam lose." },
                ['5'] = new DoorDef { Name = "Wandvertäfelung", Style = "panel", Secret = true, LockedHint = null },
            };
            def.SpecialDoors[2] = new Dictionary<char, DoorDef>
            {
            };
            def.ItemRules["key_library"] = new[] { "base" };
            def.ItemRules["key_cellar"] = new[] { "base", "library" };
            def.ItemRules["key_attic"] = new[] { "base", "library", "cellar" };
            def.ItemRules["fuse"] = new[] { "base", "library", "cellar", "attic" };
            def.ItemRules["symbolNote"] = new[] { "base", "library", "cellar", "attic" };
            def.ItemRules["battery"] = new[] { "base", "library", "cellar", "attic" };
            def.ItemRules["salt"] = new[] { "base", "library", "cellar", "attic" };
            def.ExtraItems["battery"] = 6;
            def.ExtraItems["salt"] = 3;
            return def;
        }
    }
}
