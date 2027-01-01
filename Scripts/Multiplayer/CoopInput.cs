using System.IO;
using UnityEngine;

/// <summary>클라이언트가 보내는 조작 의도. 위치·체력·공격 결과를 받지 않는다.</summary>
public sealed class CoopInput
{
    internal CoopLoadout Equipment;
    public Vector2 Move, Aim;
    public bool Mouse, Dedicated;
    int held, pressed, released;
    const int Store = 1 << 10;
    internal bool Began(Button button) => (pressed & (1 << (int)button)) != 0;
    public bool Held(Button button) => (held & (1 << (int)button)) != 0;
    public bool Released(Button button) => (released & (1 << (int)button)) != 0;
    public bool Pressed(Button button) => Consume(1 << (int)button);
    public bool StorePressed() => Consume(Store);
    bool Consume(int mask)
    {
        bool value = (pressed & mask) != 0;
        pressed &= ~mask;
        return value;
    }

    public void Capture(bool blocked, Vector2 position)
    {
        var input = InputManager.Instance;
        if (blocked || input == null) { Clear(); return; }
        Move = input.Move;
        Dedicated = input.HasStoreSkillBinding;
        Mouse = input.MouseAim && UnityEngine.InputSystem.Mouse.current != null && Camera.main != null;
        if (Mouse)
        {
            Vector3 point = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
            point.z = Mathf.Abs(Camera.main.transform.position.z);
            Aim = ((Vector2)Camera.main.ScreenToWorldPoint(point) - position).normalized;
        }
        held = 0;
        for (int i = 0; i <= (int)Button.SwapWeapon; i++)
        {
            var button = (Button)i;
            if (InputManager.Pressed(button)) pressed |= 1 << i;
            if (InputManager.Held(button)) held |= 1 << i;
            if (InputManager.Released(button)) released |= 1 << i;
        }
        if (InputManager.StoreSkillPressed()) pressed |= Store;
    }

    public bool HasEdges => pressed != 0 || released != 0;
    public void EndFrame() => pressed = released = 0;
    public void Clear()
    {
        released = held;
        held = pressed = 0;
        Move = Vector2.zero;
    }

    public void Write(BinaryWriter w)
    {
        w.Write(Move.x); w.Write(Move.y); w.Write(Aim.x); w.Write(Aim.y);
        w.Write(held); w.Write(pressed); w.Write(released);
        w.Write(Mouse); w.Write(Dedicated);
    }

    static Vector2 ReadAxis(BinaryReader r)
    {
        float x = r.ReadSingle(), y = r.ReadSingle();
        if (!float.IsFinite(x) || !float.IsFinite(y) || Mathf.Abs(x) > 1.01f || Mathf.Abs(y) > 1.01f)
            throw new InvalidDataException();
        return Vector2.ClampMagnitude(new Vector2(x, y), 1);
    }

    public void Read(BinaryReader r)
    {
        var move = ReadAxis(r);
        var aim = ReadAxis(r);
        int h = r.ReadInt32(), p = r.ReadInt32(), up = r.ReadInt32();
        bool mouse = r.ReadBoolean(), dedicated = r.ReadBoolean();
        Move = move;
        Aim = aim;
        held = h & 127;
        pressed |= p & (127 | Store);
        released |= up & 127;
        Mouse = mouse;
        Dedicated = dedicated;
    }
}
