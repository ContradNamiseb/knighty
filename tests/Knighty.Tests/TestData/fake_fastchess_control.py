import sys


def emit(line):
    sys.stdout.write(line + "\n")
    sys.stdout.flush()


def main():
    emit('{"event": "tournament_started", "schema": 1, "version": "1.8 test", '
         '"engines": ["Lc0", "Stockfish"], "total_games": 10, "concurrency": 1, "sprt": false}')
    for line in sys.stdin:
        if line.strip() in ("stop", "abort"):
            emit('{"event": "tournament_finished", "reason": "interrupted", "resumable": true}')
            return


if __name__ == "__main__":
    main()
