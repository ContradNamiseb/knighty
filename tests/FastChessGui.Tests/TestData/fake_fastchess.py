import sys
import time


def emit(line):
    sys.stdout.write(line + "\n")
    sys.stdout.flush()


def main():
    emit("Fastchess starting...")
    emit('{"event": "tournament_started", "schema": 1, "version": "1.8 test", '
         '"engines": ["Lc0", "Stockfish"], "total_games": 2, "concurrency": 2, "sprt": false}')
    for game in (1, 2):
        emit(f'{{"event": "game_started", "game": {game}, "round": 1, '
             f'"white": "Lc0", "black": "Stockfish", '
             f'"start_fen": "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", '
             f'"opening": [], "wtime": 60000, "btime": 60000}}')
    emit('{"event": "move", "game": 1, "ply": 1, "side": "white", "engine": "Lc0", '
         '"move": "e2e4", "legal": true, '
         '"fen": "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1", '
         '"time_ms": 120, "wtime": 59880, "btime": 60000, '
         '"score": {"cp": 31}, "depth": 24, "seldepth": 40, "nodes": 1200000, '
         '"nps": 97000, "tbhits": 0, "hashfull": 12, "pv": ["e2e4", "e7e5"]}')
    emit('{"event": "thinking", "game": 2, "ply": 1, "side": "white", "engine": "Lc0", '
         '"score": {"mate": 3}, "bound": "lower", "depth": 18, "seldepth": 30, '
         '"nodes": 500000, "nps": 80000, "time_ms": 6000, "pv": ["g2g4"]}')
    emit('{"event": "move", "game": 2, "ply": 1, "side": "white", "engine": "Lc0", '
         '"move": "e2e4", "legal": true, "fen": "", "time_ms": 100, '
         '"wtime": 59900, "btime": 60000}')
    emit('{"event": "weird_future_event", "game": 1, "frobnicate": true}')
    emit('{"event": "game_finished", "game": 1, "result": "1-0", '
         '"termination": "adjudication", "reason": "TC adjudication", "plies": 60}')
    emit('{"event": "game_aborted", "game": 2, "reason": "Game interrupted"}')
    emit('{"event": "tournament_finished", "reason": "games completed", "resumable": false}')
    emit("Finished match")
    sys.stderr.write("fake warning on stderr\n")
    sys.stderr.flush()
    time.sleep(0.05)


if __name__ == "__main__":
    main()
