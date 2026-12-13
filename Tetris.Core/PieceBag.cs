namespace Tetris.Core;

/// <summary>每轮将七种形状各发一次。随机状态、袋内顺序和读取位置共同决定后续序列。</summary>
internal sealed class PieceBag
{
    private uint random;
    // 垃圾格只存在于棋盘，不能加入随机袋。
    private Shape[] bag = [Shape.I, Shape.O, Shape.T, Shape.S, Shape.Z, Shape.J, Shape.L];
    private int index = 7;

    /// <summary>以给定种子初始化序列，零种子映射为固定的非零状态。</summary>
    public PieceBag(int seed) => random = seed == 0 ? 0x9E3779B9u : unchecked((uint)seed);

    /// <summary>复制尚未发出的形状及随机状态，使下一轮洗牌也可复现。</summary>
    public PieceBag Copy()
    {
        return new PieceBag(1) { random = random, bag = (Shape[])bag.Clone(), index = index };
    }

    /// <summary>取出下一块，仅在当前袋耗尽时重新洗牌。</summary>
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
