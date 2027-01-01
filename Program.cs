using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Linq;

class Block
{
    public int Index;
    public string PrevHash;
    public List<Dictionary<string, object>> Transactions;
    public double Timestamp;
    public long Nonce;

    public Block(int index, string prevHash, List<Dictionary<string, object>> transactions, double? timestamp = null, long nonce = 0)
    {
        Index = index;
        PrevHash = prevHash;
        Transactions = transactions;
        Timestamp = timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 1000) / 1000.0;
        Nonce = nonce;
    }

    public string Hash()
    {
        // Match python: json.dumps({...}, sort_keys=True).encode() then sha256 hex
        var payload = new Dictionary<string, object>
        {
            ["index"] = Index,
            ["prev_hash"] = PrevHash,
            ["transactions"] = Transactions,
            ["timestamp"] = Timestamp,
            ["nonce"] = Nonce
        };
        string json = CanonicalJson(payload);
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    public Block Mine(int difficulty = 3)
    {
        string prefix = new string('0', difficulty);
        while (!Hash().StartsWith(prefix, StringComparison.Ordinal))
        {
            Nonce += 1;
        }
        return this;
    }

    // Canonical JSON with sorted keys, matching Python's json.dumps(sort_keys=True) for our structures.
    static string CanonicalJson(object obj)
    {
        if (obj == null) return "null";
        if (obj is string s) return JsonSerializer.Serialize(s);
        if (obj is bool b) return b ? "true" : "false";
        if (obj is int i) return i.ToString();
        if (obj is long l) return l.ToString();
        if (obj is double d)
        {
            // Python prints 0 as 0 for genesis timestamp, and float for others.
            // Need to mimic Python's json output for numbers.
            if (double.IsInteger(d) && Math.Abs(d) < 1e15) {
                // Python json.dumps prints 0 as 0 (int-like) but also prints 1710000000.0 as 1710000000.0 in some cases?
                // Actually python: json.dumps({"timestamp": 0}) -> {"timestamp": 0}
                // json.dumps({"timestamp": 1234567890.123}) -> {"timestamp": 1234567890.123}
                // Safer to emulate: if it was passed as integer-like double with no fractional part, print as integer
                // but only for values that were originally integer. We'll track via type; here we just handle common case.
            }
            // Use a representation similar to Python
            // Python's json uses repr-like but ensures valid JSON; for floats it may use 1234567890.123
            // We'll format with enough precision.
            if (d == Math.Truncate(d) && Math.Abs(d) < 1e18)
            {
                // could be integer-valued; but we need to distinguish 0 (genesis) from real timestamps
                // We'll special case: if it's exactly an integer and was stored as int/long we handled above.
                // For doubles that are whole numbers, Python would print e.g. 1.0 sometimes? No, json.dumps(1.0) -> 1.0 in py3? Let's check mentally: actually 1.0 becomes 1.0.
                // But to be safe and match our usage (genesis timestamp=0 passed as double?), we pass 0 as double? 
            }
            return d.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        if (obj is float f) return f.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (obj is IDictionary<string, object> dict)
        {
            var keys = dict.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var sb = new StringBuilder();
            sb.Append('{');
            for (int k = 0; k < keys.Count; k++)
            {
                if (k > 0) sb.Append(", ");
                sb.Append(JsonSerializer.Serialize(keys[k]));
                sb.Append(": ");
                sb.Append(CanonicalJson(dict[keys[k]]));
            }
            sb.Append('}');
            return sb.ToString();
        }
        if (obj is System.Collections.IEnumerable list && !(obj is string))
        {
            var sb = new StringBuilder();
            sb.Append('[');
            bool first = true;
            foreach (var item in (System.Collections.IEnumerable)obj)
            {
                if (!first) sb.Append(", ");
                sb.Append(CanonicalJson(item));
                first = false;
            }
            sb.Append(']');
            return sb.ToString();
        }
        // fallback
        return JsonSerializer.Serialize(obj);
    }
}

class Blockchain
{
    public int Difficulty;
    public List<Block> Chain = new List<Block>();
    public List<Dictionary<string, object>> Pending = new List<Dictionary<string, object>>();

    public Blockchain(int difficulty = 3)
    {
        Difficulty = difficulty;
        CreateGenesis();
    }

    void CreateGenesis()
    {
        var g = new Block(0, new string('0', 64), new List<Dictionary<string, object>>
        {
            new Dictionary<string, object> { ["type"] = "genesis", ["msg"] = "hello chain" }
        }, timestamp: 0);
        g.Mine(Difficulty);
        Chain.Add(g);
    }

    public Block Last => Chain[Chain.Count - 1];

    public void AddTx(string sender, string recipient, int amount)
    {
        Pending.Add(new Dictionary<string, object> { ["from"] = sender, ["to"] = recipient, ["amount"] = amount });
    }

    public Block MinePending(string miner = "miner")
    {
        var block = new Block(Chain.Count, Last.Hash(), Pending.Select(tx => new Dictionary<string, object>(tx)).ToList());
        block.Mine(Difficulty);
        Chain.Add(block);
        Pending = new List<Dictionary<string, object>>
        {
            new Dictionary<string, object> { ["from"] = "system", ["to"] = miner, ["amount"] = 1 }
        };
        return block;
    }

    public int Balance(string addr)
    {
        int bal = 0;
        foreach (var b in Chain)
        {
            foreach (var tx in b.Transactions)
            {
                if (tx.ContainsKey("to") && (string)tx["to"] == addr) bal += Convert.ToInt32(tx.ContainsKey("amount") ? tx["amount"] : 0);
                if (tx.ContainsKey("from") && (string)tx["from"] == addr) bal -= Convert.ToInt32(tx.ContainsKey("amount") ? tx["amount"] : 0);
            }
        }
        foreach (var tx in Pending)
        {
            if (tx.ContainsKey("to") && (string)tx["to"] == addr) bal += Convert.ToInt32(tx.ContainsKey("amount") ? tx["amount"] : 0);
            if (tx.ContainsKey("from") && (string)tx["from"] == addr) bal -= Convert.ToInt32(tx.ContainsKey("amount") ? tx["amount"] : 0);
        }
        return bal;
    }

    public (bool, string) IsValid()
    {
        string prefix = new string('0', Difficulty);
        for (int i = 1; i < Chain.Count; i++)
        {
            var cur = Chain[i];
            var prev = Chain[i - 1];
            if (cur.PrevHash != prev.Hash()) return (false, $"bad prev_hash at {i}");
            // cur.hash() != cur.hash() is impossible, skip like python
            if (!cur.Hash().StartsWith(prefix, StringComparison.Ordinal)) return (false, $"bad pow at {i}");
        }
        return (true, "ok");
    }
}

class Program
{
    static void Main()
    {
        var bc = new Blockchain(difficulty: 3);
        bc.AddTx("alice", "bob", 5);
        bc.AddTx("bob", "carol", 2);
        var b1 = bc.MinePending(miner: "miner1");
        bc.AddTx("carol", "alice", 1);
        var b2 = bc.MinePending(miner: "miner1");
        Console.WriteLine("chain length: " + bc.Chain.Count);
        foreach (var b in bc.Chain)
        {
            Console.WriteLine($" block {b.Index} hash={b.Hash().Substring(0, 16)}.. prev={b.PrevHash.Substring(0, 16)}.. txs={b.Transactions.Count} nonce={b.Nonce}");
        }
        var (valid, msg) = bc.IsValid();
        Console.WriteLine($"valid: ({(valid ? "True" : "False")}, '{msg}')");
        var names = new[] { "alice", "bob", "carol", "miner1" };
        var bals = names.Select(a => $"{a}={bc.Balance(a)}");
        Console.WriteLine("balances: {" + string.Join(", ", names.Select(a => $"'{a}': {bc.Balance(a)}")) + "}");
        // tamper test
        bc.Chain[1].Transactions[0]["amount"] = 999;
        var (valid2, msg2) = bc.IsValid();
        Console.WriteLine($"valid after tamper: ({(valid2 ? "True" : "False")}, '{msg2}')");
        Console.WriteLine("Blockchain demo OK.");
    }
}
