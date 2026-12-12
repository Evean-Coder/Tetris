namespace Tetris.Core;

// 使用七袋出块，每袋包含七种方块。显式保存随机数状态，便于深复制。

internal sealed class PieceBag
{
    private uint random;
    // 垃圾格只存在于棋盘，不能加入随机袋。
    private Shape[] bag = [Shape.I, Shape.O, Shape.T, Shape.S, Shape.Z, Shape.J, Shape.L];
    private int index = 7;

    public PieceBag(int seed) => random = seed == 0 ? 0x9E3779B9u : unchecked((uint)seed);

    // 同时复制洗牌顺序、取出位置和随机状态，确保副本之后的出块序列一致。
    public PieceBag Copy()
    {
        return new PieceBag(1) { random = random, bag = (Shape[])bag.Clone(), index = index };
    }

    // 当前袋耗尽后用 Fisher–Yates 洗牌，再按顺序取出一块。
    public Shape Take()
    {
        if (index == bag.Length)
        {
            // 洗牌后依次取出，每一袋必定恰好包含七种方块各一个。
            for (int i = bag.Length - 1; i > 0; i--)
            {
                random ^= random << 13;
                random ^= random >> 17;
                random ^= random << 5;
                int other = (int)(random % (uint)(i + 1));
                (bag[i], bag[other]) = (bag[other], bag[i]);
            }
            index = 0;
        }

        return bag[index++];
    }
}
