using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Xna.Framework;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Monocle;

namespace Celeste.Mod.LiveMapEditor;

internal sealed class NativeObjectFactory
{
    private readonly Dictionary<string, Func<EntityData, Vector2, EntityID, Entity>> stock = new(StringComparer.Ordinal);
    private static readonly HashSet<string> attributes = new(StringComparer.Ordinal) { "Attr", "Bool", "Int", "Float", "Char", "Has" };

    public NativeObjectFactory()
    {
        // Recover the native dispatcher cases that consist of argument evaluation, one
        // entity constructor and Scene.Add. Room initialization cases are left intact.
        try
        {
            using var assembly = ModuleDefinition.ReadModule(typeof(Level).Assembly.Location);
            var method = assembly.GetType(typeof(Level).FullName).Methods.First(item => item.Name == "orig_LoadLevel");
            foreach (Instruction name in method.Body.Instructions.Where(item => item.OpCode == OpCodes.Ldstr))
            {
                if (name.Next?.Operand is not MethodReference { Name: "op_Equality", DeclaringType.FullName: "System.String" } ||
                    name.Next.Next is not { Operand: Instruction start } branch ||
                    (branch.OpCode != OpCodes.Brtrue && branch.OpCode != OpCodes.Brtrue_S) || !start.MatchLdarg(0)) continue;
                if (Compile(method, start.Next) is { } create) stock.TryAdd((string)name.Operand, create);
            }
            Logger.Log(LogLevel.Info, "LiveMapEditor", $"Discovered {stock.Count} direct native object loading cases.");
        }
        catch (Exception error) { Logger.Log(LogLevel.Warn, "LiveMapEditor", "Native object factory: " + error.Message); }
    }

    private static Func<EntityData, Vector2, EntityID, Entity>? Compile(MethodDefinition method, Instruction? instruction)
    {
        var data = Expression.Parameter(typeof(EntityData));
        var offset = Expression.Parameter(typeof(Vector2));
        var id = Expression.Parameter(typeof(EntityID));
        var stack = new List<Expression>();
        for (int count = 0; instruction != null && count < 28; count++, instruction = instruction.Next)
        {
            if (instruction.MatchLdloc(out int index))
            {
                Expression? parameter = method.Body.Variables[index].VariableType.FullName switch
                {
                    "Celeste.EntityData" => data, "Microsoft.Xna.Framework.Vector2" => offset, "Celeste.EntityID" => id, _ => null
                };
                if (parameter == null) return null;
                stack.Add(parameter);
            }
            else if (instruction.MatchLdcI4(out int integer)) stack.Add(Expression.Constant(integer));
            else if (instruction.MatchLdcR4(out float number)) stack.Add(Expression.Constant(number));
            else if (instruction.MatchLdstr(out string? text)) stack.Add(Expression.Constant(text));
            else if (instruction.Operand is FieldReference { Name: "Position", DeclaringType.FullName: "Celeste.EntityData" } &&
                instruction.OpCode == OpCodes.Ldfld)
            {
                if (Take([typeof(EntityData)]) is not { } args) return null;
                stack.Add(Expression.Field(args[0], nameof(EntityData.Position)));
            }
            else if (instruction.Operand is MethodReference callable)
            {
                if (instruction.OpCode == OpCodes.Newobj)
                {
                    if (instruction.Next?.Operand is not MethodReference { Name: "Add", DeclaringType.FullName: "Monocle.Scene" } ||
                        instruction.Next.Next?.OpCode.FlowControl is not FlowControl.Branch) return null;
                    Type? type = typeof(Level).Assembly.GetType(callable.DeclaringType.FullName.Replace('/', '+'));
                    if (type == null || !typeof(Entity).IsAssignableFrom(type) || ParameterTypes(callable) is not { } signature ||
                        stack.Count != signature.Length || Take(signature) is not { } arguments ||
                        type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, signature) is not { } ctor)
                        return null;
                    return Expression.Lambda<Func<EntityData, Vector2, EntityID, Entity>>(Expression.New(ctor, arguments), data, offset, id).Compile();
                }
                if (instruction.OpCode == OpCodes.Call && callable.DeclaringType.FullName == typeof(Vector2).FullName && callable.Name == "op_Addition")
                {
                    if (Take([typeof(Vector2), typeof(Vector2)]) is not { } args) return null;
                    stack.Add(Expression.Add(args[0], args[1]));
                }
                else if (instruction.OpCode == OpCodes.Callvirt && callable.DeclaringType.FullName == typeof(EntityData).FullName &&
                    attributes.Contains(callable.Name) && ParameterTypes(callable) is { } parameters &&
                    typeof(EntityData).GetMethod(callable.Name, parameters) is { } accessor)
                {
                    if (Take([typeof(EntityData), ..parameters]) is not { } args) return null;
                    stack.Add(Expression.Call(args[0], accessor, args.Skip(1)));
                }
                else return null;
            }
            else return null;
        }
        return null;

        Expression[]? Take(Type[] types)
        {
            if (stack.Count < types.Length) return null;
            int first = stack.Count - types.Length;
            var result = new Expression[types.Length];
            for (int i = 0; i < types.Length; i++)
            {
                Expression value = stack[first + i];
                if (value.Type == types[i]) result[i] = value;
                else if (value is ConstantExpression { Value: int flag } && types[i] == typeof(bool))
                    result[i] = Expression.Constant(flag != 0);
                else if (value is ConstantExpression { Value: int character } && types[i] == typeof(char))
                    result[i] = Expression.Constant((char)character);
                else return null;
            }
            stack.RemoveRange(first, types.Length);
            return result;
        }
    }

    private static Type[]? ParameterTypes(MethodReference method)
    {
        var types = new Type[method.Parameters.Count];
        for (int i = 0; i < types.Length; i++)
        {
            string name = method.Parameters[i].ParameterType.FullName;
            Type? type = typeof(Level).Assembly.GetType(name) ?? typeof(Vector2).Assembly.GetType(name) ?? Type.GetType(name);
            if (type == null) return null;
            types[i] = type;
        }
        return types;
    }

    public bool Supports(string name) => Level.EntityLoaders.ContainsKey(name) || stock.ContainsKey(name);

    public Entity? CreateStock(LevelData room, EntityData data, EntityID id)
    {
        Vector2 offset = new(room.Bounds.X, room.Bounds.Y);
        return stock.TryGetValue(data.Name, out var create) ? create(data, offset, id) : null;
    }
}

