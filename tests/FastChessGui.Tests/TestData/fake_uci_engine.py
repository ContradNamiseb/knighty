import sys


def main():
    moves = []
    out = sys.stdout
    def send(line):
        out.write(line + "\n")
        out.flush()
    for raw in sys.stdin:
        line = raw.strip()
        if line == "uci":
            send("id name FakeEngine 1.0")
            send("id author FastChessGui Tests")
            send("option name Hash type spin default 16 min 1 max 1024")
            send("option name Ponder type check default false")
            send("option name Style type combo default Normal var Solid var Normal")
            send("option name WeightsFile type string default C:/net.pb.gz")
            send("option name Clear Hash type button")
            send("uciok")
            sys.stderr.write("fake engine stderr\n")
            sys.stderr.flush()
        elif line == "isready":
            send("readyok")
        elif line == "ucinewgame":
            moves = []
        elif line.startswith("position"):
            moves = line.split("moves ")[1].split() if "moves " in line else []
        elif line.startswith("go"):
            if "infinite" in line:
                pass  # wait for stop
            else:
                send("info depth 1 seldepth 1 score cp 20 nodes 20 nps 2000 time 10 pv e2e4")
                send("info depth 2 seldepth 3 score cp 31 nodes 400 nps 20000 time 20 pv e2e4 e7e5")
                send("info depth 2 seldepth 3 score mate 3 lowerbound pv g2g4")
                send("bestmove e2e4 ponder e7e5")
        elif line == "stop":
            send("bestmove e2e4")
        elif line == "quit":
            return


if __name__ == "__main__":
    main()
