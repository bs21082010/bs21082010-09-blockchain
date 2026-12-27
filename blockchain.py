#!/usr/bin/env python3
"""Tiny blockchain: blocks, SHA-256 proof-of-work, validation, simple transactions."""
import hashlib, json, time

class Block:
    def __init__(self, index, prev_hash, transactions, timestamp=None, nonce=0):
        self.index=index; self.prev_hash=prev_hash; self.transactions=transactions
        self.timestamp=timestamp or time.time(); self.nonce=nonce
    def hash(self):
        payload = json.dumps({
            "index": self.index, "prev_hash": self.prev_hash,
            "transactions": self.transactions, "timestamp": self.timestamp, "nonce": self.nonce
        }, sort_keys=True).encode()
        return hashlib.sha256(payload).hexdigest()
    def mine(self, difficulty=3):
        prefix = "0" * difficulty
        while not self.hash().startswith(prefix):
            self.nonce += 1
        return self

class Blockchain:
    def __init__(self, difficulty=3):
        self.difficulty=difficulty
        self.chain=[]
        self.pending=[]
        self.create_genesis()
    def create_genesis(self):
        g = Block(0, "0"*64, [{"type":"genesis","msg":"hello chain"}], timestamp=0)
        g.mine(self.difficulty)
        self.chain.append(g)
    @property
    def last(self): return self.chain[-1]
    def add_tx(self, sender, recipient, amount):
        self.pending.append({"from":sender,"to":recipient,"amount":amount})
    def mine_pending(self, miner="miner"):
        block = Block(len(self.chain), self.last.hash(), self.pending[:])
        block.mine(self.difficulty)
        self.chain.append(block)
        self.pending=[{"from":"system","to":miner,"amount":1}]  # reward
        return block
    def balance(self, addr):
        bal=0
        for b in self.chain:
            for tx in b.transactions:
                if tx.get("to")==addr: bal+=tx.get("amount",0)
                if tx.get("from")==addr: bal-=tx.get("amount",0)
        for tx in self.pending:
            if tx.get("to")==addr: bal+=tx.get("amount",0)
            if tx.get("from")==addr: bal-=tx.get("amount",0)
        return bal
    def is_valid(self):
        prefix="0"*self.difficulty
        for i in range(1,len(self.chain)):
            cur, prev = self.chain[i], self.chain[i-1]
            if cur.prev_hash != prev.hash(): return False, f"bad prev_hash at {i}"
            if cur.hash() != cur.hash(): return False, "impossible"
            if not cur.hash().startswith(prefix): return False, f"bad pow at {i}"
        return True, "ok"

if __name__ == "__main__":
    bc = Blockchain(difficulty=3)
    bc.add_tx("alice","bob", 5)
    bc.add_tx("bob","carol", 2)
    b1 = bc.mine_pending(miner="miner1")
    bc.add_tx("carol","alice", 1)
    b2 = bc.mine_pending(miner="miner1")
    print("chain length:", len(bc.chain))
    for b in bc.chain:
        print(f" block {b.index} hash={b.hash()[:16]}.. prev={b.prev_hash[:16]}.. txs={len(b.transactions)} nonce={b.nonce}")
    print("valid:", bc.is_valid())
    print("balances:", {a: bc.balance(a) for a in ["alice","bob","carol","miner1"]})
    # tamper test
    bc.chain[1].transactions[0]["amount"] = 999
    print("valid after tamper:", bc.is_valid())
    print("Blockchain demo OK.")
