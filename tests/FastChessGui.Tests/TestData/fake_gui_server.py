import json
import sys
import threading
import time

moves = []
out_lock = threading.Lock()


def send(obj):
    with out_lock:
        sys.stdout.write(json.dumps(obj) + "\n")
        sys.stdout.flush()


def state():
    fen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1" if not moves else "after-moves-fen"
    side = "white" if len(moves) % 2 == 0 else "black"
    return {
        "fen": fen,
        "start_fen": "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
        "side": side,
        "in_check": False,
        "game_over": False,
        "result": "ongoing",
        "termination": "none",
        "legal_moves": ["e2e4", "d2d4"],
        "legal_san": ["e4", "d4"],
        "history": [{"uci": m, "san": "e4", "fen": "history-fen"} for m in moves],
    }


def go_async(engine, move):
    time.sleep(0.05)
    send({"event": "engine_info", "engine": engine, "depth": 12, "seldepth": 20,
          "score": {"cp": 31}, "nodes": 1000, "nps": 5000, "time_ms": 20,
          "multipv": 1, "pv": ["e2e4", "e7e5"], "pv_san": ["e4", "e5"]})
    send({"event": "bestmove", "engine": engine, "move": move, "ok": True})


def main():
    send({"event": "hello", "protocol": "fastchess-gui/1", "version": "fake"})
    for raw in sys.stdin:
        line = raw.strip()
        if not line:
            continue
        req = json.loads(line)
        cmd = req.get("cmd")
        rid = req.get("id")
        if cmd == "ping":
            send({"event": "reply", "id": rid, "ok": True})
        elif cmd == "set_position":
            ms = req.get("moves") or []
            if ms and ms[0] == "bad":
                send({"event": "reply", "id": rid, "ok": False, "error": "illegal move: bad"})
            else:
                moves[:] = ms
                r = state(); r.update({"event": "reply", "id": rid, "ok": True})
                send(r)
        elif cmd == "apply_move":
            mv = req.get("move")
            if mv == "e2e5" or mv == "bad":
                send({"event": "reply", "id": rid, "ok": False, "error": "illegal move: " + str(mv)})
            else:
                moves.append(mv)
                r = state(); r.update({"event": "reply", "id": rid, "ok": True, "move": mv, "san": "e4"})
                send(r)
        elif cmd == "import_pgn":
            if "ILLEGAL" in req.get("pgn", ""):
                send({"event": "reply", "id": rid, "ok": False, "error": "pgn parse failed"})
            else:
                moves[:] = ["e2e4", "e7e5", "g1f3"]
                r = state(); r.update({"event": "reply", "id": rid, "ok": True})
                send(r)
        elif cmd == "export_pgn":
            send({"event": "reply", "id": rid, "ok": True,
                  "pgn": '[Event "FastChess GUI"]\n\n1. e4 e5 2. Nf3 *\n'})
        elif cmd == "engine_load":
            send({"event": "reply", "id": rid, "ok": True, "engine": req.get("engine_id"),
                  "name": "FakeEngine 1.0", "author": "Tests",
                  "options": [
                      {"name": "Hash", "type": "spin", "value": "16", "min": "1", "max": "1024"},
                      {"name": "Style", "type": "combo", "value": "Normal", "vars": ["Solid", "Normal"]},
                      {"name": "WeightsFile", "type": "string", "value": req.get("options", {}).get("WeightsFile", "")},
                  ]})
        elif cmd == "engine_newgame":
            send({"event": "reply", "id": rid, "ok": True})
        elif cmd == "engine_setoption":
            send({"event": "reply", "id": rid, "ok": True})
        elif cmd == "engine_go":
            send({"event": "reply", "id": rid, "ok": True})
            threading.Thread(target=go_async, args=(req.get("engine_id"), "e2e4"), daemon=True).start()
        elif cmd == "engine_stop":
            send({"event": "reply", "id": rid, "ok": True})
        elif cmd == "engine_unload":
            send({"event": "reply", "id": rid, "ok": True})
        elif cmd == "engine_compliance":
            send({"event": "reply", "id": rid, "ok": True, "compliant": True})
        else:
            send({"event": "reply", "id": rid, "ok": False, "error": "unknown command: " + str(cmd)})


if __name__ == "__main__":
    main()
