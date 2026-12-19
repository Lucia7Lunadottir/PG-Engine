using System.Text.Json;
using System.Text.Json.Serialization;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

/// <summary>
/// «Аниматор» на общем API графов (20.12.2026): старый .pgcontroller и он же, переведённый
/// editor/pg_editor/core/anim/controller_graph.py, игра читает в один и тот же Controller — состояния по тем же номерам,
/// переходы в том же порядке, группы, Entry, Any State, Exit, условия, маски и скрипты.
/// </summary>
public class ControllerGraphTests
{
    /// <summary>Старый вид: группы, вход по условию в группу и в слой, Any State, выход, Blend Tree, маска, скрипты.</summary>
    private const string Old = """
        {
         "parameters": [
          {
           "name": "Speed",
           "type": "Float",
           "default": 0.0
          },
          {
           "name": "Jump",
           "type": "Trigger",
           "default": 0.0
          },
          {
           "name": "Grounded",
           "type": "Bool",
           "default": 1.0
          },
          {
           "name": "Mode",
           "type": "Int",
           "default": 0.0
          }
         ],
         "layers": [
          {
           "name": "Base Layer",
           "weight": 1.0,
           "mask": null,
           "default": "idle",
           "states": {
            "idle": {
             "name": "Idle",
             "x": 0,
             "y": 0,
             "motions": [
              {
               "clip": "Clips/Idle.anim",
               "threshold": 0,
               "speed": 1.0,
               "x": 0.0,
               "y": 0.0
              }
             ],
             "tree": "Line",
             "blend": "",
             "blendY": "",
             "speed": 1.0,
             "speedParameter": "",
             "group": "",
             "behaviours": [
              {
               "type": "Footsteps",
               "values": {
                "Loud": 2
               }
              }
             ]
            },
            "run": {
             "name": "Run",
             "x": 300,
             "y": 0,
             "motions": [
              {
               "clip": "Clips/Walk.anim",
               "threshold": 0,
               "speed": 1.0,
               "x": 0.0,
               "y": 0.0
              },
              {
               "clip": "Clips/Run.anim",
               "threshold": 1,
               "speed": 1.0,
               "x": 0.0,
               "y": 0.0
              }
             ],
             "tree": "Line",
             "blend": "Speed",
             "blendY": "",
             "speed": 1.0,
             "speedParameter": "",
             "group": "",
             "behaviours": []
            },
            "fall": {
             "name": "Fall",
             "x": 0,
             "y": 0,
             "motions": [
              {
               "clip": "Clips/Fall.anim",
               "threshold": 0,
               "speed": 1.0,
               "x": 0.0,
               "y": 0.0
              }
             ],
             "tree": "Line",
             "blend": "",
             "blendY": "",
             "speed": 1.0,
             "speedParameter": "",
             "group": "air",
             "behaviours": []
            },
            "land": {
             "name": "Land",
             "x": 300,
             "y": 0,
             "motions": [
              {
               "clip": "Clips/Land.anim",
               "threshold": 0,
               "speed": 1.0,
               "x": 0.0,
               "y": 0.0
              }
             ],
             "tree": "Line",
             "blend": "",
             "blendY": "",
             "speed": 1.0,
             "speedParameter": "",
             "group": "air",
             "behaviours": []
            }
           },
           "groups": {
            "air": {
             "name": "Air",
             "x": 0,
             "y": 200,
             "parent": "",
             "default": "fall",
             "behaviours": [
              {
               "type": "AirControl",
               "values": {
                "Drag": 0.5
               }
              }
             ]
            }
           },
           "transitions": [
            {
             "id": "t1",
             "from": "idle",
             "to": "run",
             "conditions": [
              {
               "parameter": "Speed",
               "mode": "Greater",
               "value": 0.1
              }
             ],
             "exitTime": null,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            },
            {
             "id": "t2",
             "from": "run",
             "to": "idle",
             "conditions": [
              {
               "parameter": "Speed",
               "mode": "Less",
               "value": 0.1
              }
             ],
             "exitTime": 0.9,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            },
            {
             "id": "t3",
             "from": "any",
             "to": "air",
             "conditions": [
              {
               "parameter": "Jump",
               "mode": "If",
               "value": 0
              }
             ],
             "exitTime": null,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": true
            },
            {
             "id": "t4",
             "from": "entry:air",
             "to": "land",
             "conditions": [
              {
               "parameter": "Grounded",
               "mode": "If",
               "value": 0
              }
             ],
             "exitTime": null,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            },
            {
             "id": "t5",
             "from": "fall",
             "to": "land",
             "conditions": [
              {
               "parameter": "Grounded",
               "mode": "If",
               "value": 0
              }
             ],
             "exitTime": null,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            },
            {
             "id": "t6",
             "from": "land",
             "to": "exit",
             "conditions": [],
             "exitTime": 0.8,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            },
            {
             "id": "t7",
             "from": "air",
             "to": "idle",
             "conditions": [],
             "exitTime": null,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            },
            {
             "id": "t8",
             "from": "entry:",
             "to": "run",
             "conditions": [
              {
               "parameter": "Mode",
               "mode": "Equals",
               "value": 2
              }
             ],
             "exitTime": null,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            }
           ]
          },
          {
           "name": "Arms",
           "weight": 0.5,
           "mask": [
            "Arm.L",
            "Arm.R"
           ],
           "default": "wave",
           "states": {
            "wave": {
             "name": "Wave",
             "x": 0,
             "y": 0,
             "motions": [
              {
               "clip": "Clips/Wave.anim",
               "threshold": 0,
               "speed": 1.0,
               "x": 0.0,
               "y": 0.0
              }
             ],
             "tree": "Line",
             "blend": "",
             "blendY": "",
             "speed": 1.0,
             "speedParameter": "",
             "group": "",
             "behaviours": []
            }
           },
           "groups": {},
           "transitions": [
            {
             "id": "t9",
             "from": "wave",
             "to": "wave",
             "conditions": [],
             "exitTime": 1.0,
             "duration": 0.2,
             "fixed": true,
             "offset": 0.0,
             "toSelf": false
            }
           ]
          }
         ]
        }
        """;

    /// <summary>То же после controller_graph.to_graph.</summary>
    private const string New = """
        {
         "format": 1,
         "kind": "AnimatorGraph",
         "values": {
          "Parameters": [
           {
            "Name": "Speed",
            "Type": "Float",
            "Default": 0.0
           },
           {
            "Name": "Jump",
            "Type": "Trigger",
            "Default": 0.0
           },
           {
            "Name": "Grounded",
            "Type": "Bool",
            "Default": 1.0
           },
           {
            "Name": "Mode",
            "Type": "Int",
            "Default": 0.0
           }
          ]
         },
         "layers": [
          {
           "id": "f19ca1e19e36",
           "name": "Base Layer",
           "values": {
            "Weight": 1.0,
            "Masked": false,
            "Mask": [],
            "Default": "idle"
           }
          },
          {
           "id": "cbe075a07bd0",
           "name": "Arms",
           "values": {
            "Weight": 0.5,
            "Masked": true,
            "Mask": [
             "Arm.L",
             "Arm.R"
            ],
            "Default": "wave"
           }
          }
         ],
         "nodes": {
          "idle": {
           "type": "State",
           "values": {
            "Name": "Idle",
            "Motions": [
             {
              "Clip": "Clips/Idle.anim",
              "Threshold": 0.0,
              "Speed": 1.0,
              "X": 0.0,
              "Y": 0.0
             }
            ],
            "Tree": "Line",
            "Blend": "",
            "BlendY": "",
            "Speed": 1.0,
            "SpeedParameter": ""
           },
           "behaviours": [
            {
             "type": "Footsteps",
             "values": {
              "Loud": 2
             }
            }
           ],
           "x": 0.0,
           "y": 0.0,
           "layer": "f19ca1e19e36"
          },
          "run": {
           "type": "State",
           "values": {
            "Name": "Run",
            "Motions": [
             {
              "Clip": "Clips/Walk.anim",
              "Threshold": 0.0,
              "Speed": 1.0,
              "X": 0.0,
              "Y": 0.0
             },
             {
              "Clip": "Clips/Run.anim",
              "Threshold": 1.0,
              "Speed": 1.0,
              "X": 0.0,
              "Y": 0.0
             }
            ],
            "Tree": "Line",
            "Blend": "Speed",
            "BlendY": "",
            "Speed": 1.0,
            "SpeedParameter": ""
           },
           "behaviours": [],
           "x": 300.0,
           "y": 0.0,
           "layer": "f19ca1e19e36"
          },
          "fall": {
           "type": "State",
           "values": {
            "Name": "Fall",
            "Motions": [
             {
              "Clip": "Clips/Fall.anim",
              "Threshold": 0.0,
              "Speed": 1.0,
              "X": 0.0,
              "Y": 0.0
             }
            ],
            "Tree": "Line",
            "Blend": "",
            "BlendY": "",
            "Speed": 1.0,
            "SpeedParameter": ""
           },
           "behaviours": [],
           "x": 0.0,
           "y": 0.0,
           "layer": "f19ca1e19e36",
           "group": "air"
          },
          "land": {
           "type": "State",
           "values": {
            "Name": "Land",
            "Motions": [
             {
              "Clip": "Clips/Land.anim",
              "Threshold": 0.0,
              "Speed": 1.0,
              "X": 0.0,
              "Y": 0.0
             }
            ],
            "Tree": "Line",
            "Blend": "",
            "BlendY": "",
            "Speed": 1.0,
            "SpeedParameter": ""
           },
           "behaviours": [],
           "x": 300.0,
           "y": 0.0,
           "layer": "f19ca1e19e36",
           "group": "air"
          },
          "air": {
           "type": "Group",
           "values": {
            "Name": "Air",
            "Default": "fall"
           },
           "behaviours": [
            {
             "type": "AirControl",
             "values": {
              "Drag": 0.5
             }
            }
           ],
           "x": 0.0,
           "y": 200.0,
           "layer": "f19ca1e19e36"
          },
          "822b26ed36df": {
           "type": "Entry",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "f19ca1e19e36"
          },
          "b9d8b74fe35c": {
           "type": "Entry",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "f19ca1e19e36",
           "group": "air"
          },
          "2766d6fdc510": {
           "type": "Exit",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "f19ca1e19e36"
          },
          "a34960ea6df5": {
           "type": "Exit",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "f19ca1e19e36",
           "group": "air"
          },
          "d36b5e955ae6": {
           "type": "AnyState",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "f19ca1e19e36"
          },
          "t1": {
           "type": "link",
           "from": [
            "idle",
            "Out"
           ],
           "to": [
            "run",
            "In"
           ],
           "values": {
            "Conditions": [
             {
              "Parameter": "Speed",
              "Mode": "Greater",
              "Value": 0.1
             }
            ],
            "HasExitTime": false,
            "ExitTime": 0.9,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          },
          "t2": {
           "type": "link",
           "from": [
            "run",
            "Out"
           ],
           "to": [
            "idle",
            "In"
           ],
           "values": {
            "Conditions": [
             {
              "Parameter": "Speed",
              "Mode": "Less",
              "Value": 0.1
             }
            ],
            "HasExitTime": true,
            "ExitTime": 0.9,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          },
          "t3": {
           "type": "link",
           "from": [
            "d36b5e955ae6",
            "Out"
           ],
           "to": [
            "air",
            "In"
           ],
           "values": {
            "Conditions": [
             {
              "Parameter": "Jump",
              "Mode": "If",
              "Value": 0.0
             }
            ],
            "HasExitTime": false,
            "ExitTime": 0.9,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": true
           }
          },
          "t4": {
           "type": "link",
           "from": [
            "b9d8b74fe35c",
            "Out"
           ],
           "to": [
            "land",
            "In"
           ],
           "values": {
            "Conditions": [
             {
              "Parameter": "Grounded",
              "Mode": "If",
              "Value": 0.0
             }
            ],
            "HasExitTime": false,
            "ExitTime": 0.9,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          },
          "t5": {
           "type": "link",
           "from": [
            "fall",
            "Out"
           ],
           "to": [
            "land",
            "In"
           ],
           "values": {
            "Conditions": [
             {
              "Parameter": "Grounded",
              "Mode": "If",
              "Value": 0.0
             }
            ],
            "HasExitTime": false,
            "ExitTime": 0.9,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          },
          "t6": {
           "type": "link",
           "from": [
            "land",
            "Out"
           ],
           "to": [
            "a34960ea6df5",
            "In"
           ],
           "values": {
            "Conditions": [],
            "HasExitTime": true,
            "ExitTime": 0.8,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          },
          "t7": {
           "type": "link",
           "from": [
            "air",
            "Out"
           ],
           "to": [
            "idle",
            "In"
           ],
           "values": {
            "Conditions": [],
            "HasExitTime": false,
            "ExitTime": 0.9,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          },
          "t8": {
           "type": "link",
           "from": [
            "822b26ed36df",
            "Out"
           ],
           "to": [
            "run",
            "In"
           ],
           "values": {
            "Conditions": [
             {
              "Parameter": "Mode",
              "Mode": "Equals",
              "Value": 2.0
             }
            ],
            "HasExitTime": false,
            "ExitTime": 0.9,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          },
          "wave": {
           "type": "State",
           "values": {
            "Name": "Wave",
            "Motions": [
             {
              "Clip": "Clips/Wave.anim",
              "Threshold": 0.0,
              "Speed": 1.0,
              "X": 0.0,
              "Y": 0.0
             }
            ],
            "Tree": "Line",
            "Blend": "",
            "BlendY": "",
            "Speed": 1.0,
            "SpeedParameter": ""
           },
           "behaviours": [],
           "x": 0.0,
           "y": 0.0,
           "layer": "cbe075a07bd0"
          },
          "41668fd84b40": {
           "type": "Entry",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "cbe075a07bd0"
          },
          "3ab96aafd1a7": {
           "type": "Exit",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "cbe075a07bd0"
          },
          "9d0c03a85cff": {
           "type": "AnyState",
           "x": 0.0,
           "y": 0.0,
           "values": {},
           "layer": "cbe075a07bd0"
          },
          "t9": {
           "type": "link",
           "from": [
            "wave",
            "Out"
           ],
           "to": [
            "wave",
            "In"
           ],
           "values": {
            "Conditions": [],
            "HasExitTime": true,
            "ExitTime": 1.0,
            "Duration": 0.2,
            "Fixed": true,
            "Offset": 0.0,
            "ToSelf": false
           }
          }
         }
        }
        """;

    [Fact]
    public void OldAndConvertedFilesGiveTheSameController()
    {
        var old = Controller.Read(JsonDocument.Parse(Old).RootElement);
        var converted = Controller.Read(JsonDocument.Parse(New).RootElement);
        Assert.Equal(2, converted.Layers.Count);
        Assert.Equal(4, converted.Layers[0].States.Count);
        Assert.Equal(Describe(old), Describe(converted));
    }

    /// <summary>
    /// Её контроллеры: пары «старый файл» и «переведённый» в папке PG_CONTROLLER_PAIRS (name.old.pgcontroller,
    /// name.new.pgcontroller). Без папки тест ничего не проверяет — его запускают руками, читая её проект.
    /// </summary>
    [Fact]
    public void HerControllersReadTheSameAfterConversion()
    {
        string? folder = Environment.GetEnvironmentVariable("PG_CONTROLLER_PAIRS");
        if (folder is null) return;
        var pairs = Directory.GetFiles(folder, "*.old.pgcontroller");
        Assert.NotEmpty(pairs);
        foreach (string oldPath in pairs)
        {
            string newPath = oldPath.Replace(".old.pgcontroller", ".new.pgcontroller");
            var old = Controller.Read(JsonDocument.Parse(File.ReadAllText(oldPath)).RootElement);
            var converted = Controller.Read(JsonDocument.Parse(File.ReadAllText(newPath)).RootElement);
            Assert.True(Describe(old) == Describe(converted), Path.GetFileName(oldPath));
        }
    }

    /// <summary>Контроллер целиком текстом: так два контроллера сравниваются поле в поле.</summary>
    private static string Describe(Controller controller) => JsonSerializer.Serialize(controller, Options);

    private static readonly JsonSerializerOptions Options = new() { Converters = { new ElementWriter() } };

    /// <summary>Значения скриптов (JsonElement): пустое — null, иначе как есть.</summary>
    private sealed class ElementWriter : JsonConverter<JsonElement>
    {
        public override JsonElement Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => JsonElement.ParseValue(ref reader);

        public override void Write(Utf8JsonWriter writer, JsonElement value, JsonSerializerOptions options)
        {
            if (value.ValueKind == JsonValueKind.Undefined) writer.WriteNullValue();
            else value.WriteTo(writer);
        }
    }
}
