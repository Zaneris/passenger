using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Passenger.Tests.Debugging;

/// <summary>A program of what <see cref="RandomPrograms"/> makes none of, saying what it does as those do: arrays of several
/// dimensions, pointers, refs, spans, wide and native numbers, a catch gone back from, filters in a recursion, generic methods that call one
/// another, two threads in one loop, and loops of more turns than their reads are kept of. A line written "@a b| statement" says those
/// locals first.</summary>
internal static partial class ShapesProgram
{
    public static string Text()
    {
        StringBuilder text = new();
        foreach ((int at, string line) in $"{RandomPrograms.Head}\n{Shapes}\n{RandomPrograms.Tail}".ReplaceLineEndings("\n").Split('\n').Index())
        {
            text.Append(Said().Replace(line, said => $"Log.At(id, {(at + 1).ToString(CultureInfo.InvariantCulture)}{string.Concat(said.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(local => $", \"{local}\", {local}"))}); /**/ ")).Append('\n');
        }
        return text.ToString();
    }

    [GeneratedRegex(@"@([\w ]*)\| ")]
    private static partial Regex Said();

    private const string Shapes = """
            static int Grids(int id, string text)
            {
                @text| string[,] names = new string[2, 3];
                @text| int n = int.Parse(text);
                @text n| names[1, n % 3] = "x" + n;
                @text n| string got = names[1, n % 3];
                @text n got| int[,] numbers = new int[2, 2] { { 1, 2 }, { 3, n } };
                @text n got| int[][,] deep = { numbers, null };
                @text n got| int sum = 0;
                foreach (int each in numbers)
                {
                    @text n got sum each| sum += each;
                }
                @text n got sum| ref int at = ref numbers[1, 1];
                @text n got sum| at = sum * 2;
                @text n got sum| int after = numbers[1, 1] + deep[0][0, 1];
                @text n got sum after| return after + got.Length;
            }

            static int GridOf(int id, string[,] names, Pair[,,] pairs, int n, string text)
            {
                @n text| int count = names.Length + n;
                @n text count| pairs[0, 0, 0].Grow(count);
                @n text count| Pair first = pairs[0, 0, 0];
                @n text count| n = first.A;
                @n text count| text = names[0, 0] ?? text;
                @n text count| return n;
            }

            static ref int Largest(int[] of)
            {
                int k = 0;
                for (int i = 1; i < of.Length; i++) { if (of[i] > of[k]) { k = i; } }
                return ref of[k];
            }

            static int Refs(int id, int n)
            {
                @n| int[] all = { 3, 9, 4 };
                @n| ref int big = ref Largest(all);
                @n| big = 1;
                @n| int then = all[1];
                @n then| big++;
                @n then| ref int other = ref (n > 2 ? ref all[0] : ref all[2]);
                @n then| other += n;
                @n then| int read = other;
                @n then read| ref int mine = ref then;
                @n then read| mine = read * 2;
                @n then read| int twice = then + all[1];
                @n then read twice| Swap(ref mine, twice);
                @n then read twice| mine = ref twice;
                @n then read twice| mine = 77;
                @n then read twice| Largest(all) = then;
                @n then read twice| return all[0] + all[1] + all[2] + twice;
            }

            static int Spans(int id, string text, int n)
            {
                @text n| Span<int> part = stackalloc int[4];
                @text n| for (int i = 0; i < part.Length; i++)
                {
                    @text n i| part[i] = i * n;
                }
                @text n| int sum = 0;
                foreach (int each in part)
                {
                    @text n sum each| sum += each;
                }
                @text n sum| ReadOnlySpan<char> chars = text.AsSpan(1);
                @text n sum| int length = chars.Length;
                @text n sum length| char first = chars[0];
                @text n sum length first| ref readonly char last = ref chars[length - 1];
                @text n sum length first| char shown = last;
                @text n sum length first shown| Span<int> rest = part[1..];
                @text n sum length first shown| rest[0] = 100;
                @text n sum length first shown| sum = part[1] + rest.Length;
                @text n sum length first shown| return sum + shown;
            }

            static unsafe int Pointers(int id, int n)
            {
                @n| int[] all = { 1, 2, 3 };
                @n| delegate*<int, int, int> none = null;
                @n| int own = int.Parse("5");
                @n own| int* at = &own;
                @n own| *at = 12;
                @n own| int then = own;
                fixed (int* first = all)
                {
                    @n own then| int k = 0;
                    while (k < 3)
                    {
                        @n own then k| first[k] += k * n;
                        @n own then k| k++;
                    }
                    @n own then k| then = first[2];
                }
                @n own then| byte* few = stackalloc byte[8];
                @n own then| *(short*)few = (short)then;
                @n own then| then = few[0] + all[1];
                @n own then| Pair pair = new Pair(n, 2.5, "p");
                @n own then| Pair* held = &pair;
                @n own then| (*held).A = 41;
                @n own then| then = pair.A;
                @n own then| return none == null ? then : 0;
            }

            static int Added(int one, int two)
            {
                return one + two;
            }

            static unsafe int ByPointer(int id, int n)
            {
                @n| delegate*<int, int, int> add = &Added;
                @n| int sum = add(n, 5);
                @n sum| return sum;
            }

            static double Wide(int id, int n, ulong given)
            {
                @n given| ulong big = ulong.MaxValue - (ulong)n;
                @n given big| ulong third = big / 3;
                @n given big third| double real = big;
                @n given big third real| float single = (float)big;
                @n given big third real single| single = (float)given;
                @n given big third real single| nint wide = (nint)n * 3;
                @n given big third real single wide| nuint unsigned = (nuint)third;
                @n given big third real single wide unsigned| ulong shifted = big >> 5;
                @n given big third real single wide unsigned shifted| long signed = unchecked((long)big);
                @n given big third real single wide unsigned shifted signed| bool more = big > third;
                @n given big third real single wide unsigned shifted signed more| ulong left = big % 1000;
                @n given big third real single wide unsigned shifted signed more left| uint low = unchecked((uint)big);
                @n given big third real single wide unsigned shifted signed more left low| signed >>= 3;
                @n given big third real single wide unsigned shifted signed more left low| wide <<= 40;
                @n given big third real single wide unsigned shifted signed more left low| n = (int)(wide >> 38);
                @n given big third real single wide unsigned shifted signed more left low| real = low;
                @n given big third real single wide unsigned shifted signed more left low| return real + single;
            }

            static int Again(int id, int most)
            {
                @most| int tries = 0;
            again:
                @most tries| tries++;
                try
                {
                    @most tries| if (tries < most)
                    {
                        @most tries| throw new InvalidOperationException("again " + tries);
                    }
                }
                catch (InvalidOperationException thrown)
                {
                    @most tries| string why = thrown.Message;
                    @most tries why| if (tries < 9)
                    {
                        @most tries why| goto again;
                    }
                }
                finally
                {
                    @most tries| total += tries;
                }
                @most tries| return tries;
            }

            static int Checked(int id, int n)
            {
                @n| int made = checked(n * 1000);
                try
                {
                    @n made| for (int i = 0; i < 9; i++)
                    {
                        @n made i| made = checked(made * 1000);
                    }
                }
                catch (OverflowException)
                {
                    @n made| made = -1;
                }
                @n made| byte small = checked((byte)n);
                @n made small| uint less = checked((uint)n - 1u);
                try
                {
                    @n made small less| small = checked((byte)(n * 100));
                }
                catch (OverflowException)
                {
                    @n made small less| less = checked((uint)small * 2u);
                }
                @n made small less| long wide = checked((long)less * int.MaxValue);
                @n made small less wide| ulong wider = checked((ulong)wide + 5ul);
                @n made small less wide wider| return (int)less;
            }

            static int Captured(int id, string text)
            {
                @text| int.TryParse(text, out int got);
                @text got| Func<int> more = () => got + 1;
                @text got| int then = more();
                @text got then| int.TryParse("17", out got);
                @text got then| then = more() + got;
                @text got then| Action up = () => { got *= 2; };
                @text got then| up();
                @text got then| got++;
                @text got then| for (int i = 0; i < 3; i++)
                {
                    @text got then i| int mine = i * got;
                    @text got then i mine| up += () => { mine++; got += mine; };
                    @text got then i mine| up();
                    @text got then i mine| then += mine;
                }
                @text got then| ref int same = ref got;
                @text got then| same = 5;
                @text got then| then = got;
                @text got then| got = 6;
                @text got then| same++;
                @text got then| return then + got;
            }

            static async Task<int> Awaited(int id, int n)
            {
                @n| int held = 1; int kept = n;
                @n held kept| Func<Task> up = async () => { await Task.Yield(); held += kept; await Task.Delay(1); held *= 2; };
                @n held kept| await up();
                @n held kept| int then = held + kept;
                @n held kept then| await up();
                @n held kept then| Pair pair = new Pair(n, held, "p");
                @n held kept then| pair.Grow(3);
                @n held kept then| Swap(ref pair.A, n);
                @n held kept then| then = pair.A;
                @n held kept then| return then + held;
            }

            static bool Asks(int held, int depth) => held % 7 != depth + 100;

            static int Filtered(int id, int depth)
            {
                @depth| int here = depth * 10 + 1;
                try
                {
                    @depth here| if (depth == 0)
                    {
                        @depth here| throw new InvalidOperationException("deep");
                    }
                    @depth here| here += Filtered(Ids.Next(), depth - 1);
                }
                catch (InvalidOperationException) when (Asks(here + depth, depth) && depth > 1 && Asks(here, depth))
                {
                    @depth here| here = -here;
                }
                @depth here| return here;
            }

            static T Chosen<T>(int id, T one, T two, int count)
            {
                @one two count| T held = one;
                @one two count held| for (int i = 0; i < count; i++)
                {
                    @one two count held i| held = i % 3 == 0 ? two : one;
                    @one two count held i| if (i % 2 == 0 && count > 1)
                    {
                        @one two count held i| Chosen<long>(Ids.Next(), i, count, 0);
                        @one two count held i| Chosen<int>(Ids.Next(), i, count, 1);
                    }
                }
                @one two count held| return held;
            }

            static int Hot(int id, int turns)
            {
                @turns| Node node = new Node(turns);
                @turns| int sum = 0;
                @turns sum| for (int i = 0; i < turns; i++)
                {
                    @turns sum i| node.Count = i ^ node.Count;
                    @turns sum i| sum += node.Count & 3;
                }
                @turns sum| return sum;
            }

            static bool running; static int stepped;

            static bool Step()
            {
                // Long enough for its reads to be asked for again, and let be, more than once.
                if (++stepped % 2_000 == 0) { Thread.Sleep(120); }
                return stepped < 40_000;
            }

            static int Same(int id)
            {
                @| running = true;
                @| int times = 0;
                while (running)
                {
                    @times| running = Step();
                }
                @times| return times;
            }

            static void Tried(Action what)
            {
                try { what(); } catch (Exception e) { Console.WriteLine(e.GetType().Name); }
            }

            static void Main()
            {
                Tried(() => Grids(Ids.Next(), "5"));
                Tried(() => GridOf(Ids.Next(), new string[1, 1], new Pair[1, 1, 1], 5, "t"));
                Tried(() => Refs(Ids.Next(), 5));
                Tried(() => Refs(Ids.Next(), 1));
                Tried(() => Spans(Ids.Next(), "héllo", 6));
                Tried(() => Pointers(Ids.Next(), 6));
                Tried(() => ByPointer(Ids.Next(), 6));
                Tried(() => Wide(Ids.Next(), 6, 9007199791611905));
                Tried(() => Wide(Ids.Next(), 1, 16777217));
                Tried(() => Again(Ids.Next(), 4));
                Tried(() => Checked(Ids.Next(), 7));
                Tried(() => Checked(Ids.Next(), 0));
                Tried(() => Captured(Ids.Next(), "12"));
                Tried(() => Awaited(Ids.Next(), 4).GetAwaiter().GetResult());
                Tried(() => Filtered(Ids.Next(), 6));
                Tried(() => Chosen(Ids.Next(), "a", "b", 5));
                Tried(() => Chosen(Ids.Next(), 1, 2, 6));
                Tried(() => Chosen(Ids.Next(), 1L, 2L, 6));
                Tried(() => Chosen(Ids.Next(), 1.5, 2.5, 3));
                for (int i = 0; i < 40; i++)
                {
                    Tried(() => Chosen(Ids.Next(), i, 2L * i, 2));
                }
                Thread one = new Thread(() => Hot(Ids.Next(), 9_000)), two = new Thread(() => Hot(Ids.Next(), 9_000));
                one.Start(); two.Start(); one.Join(); two.Join();
                Tried(() => Same(Ids.Next()));
                Log.Close();
                Console.WriteLine("ended"); // ended
            }
        }
        """;
}
