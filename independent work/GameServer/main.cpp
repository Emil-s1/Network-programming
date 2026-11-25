#include <algorithm>
#include <array>
#include <chrono>
#include <cstring>
#include <iostream>
#include <map>
#include <mutex>
#include <random>
#include <sstream>
#include <string>
#include <thread>
#include <vector>

#ifdef _WIN32
#define _WIN32_WINNT 0x0601
#include <winsock2.h>
#include <ws2tcpip.h>
#pragma comment(lib, "Ws2_32.lib")
using socket_t = SOCKET;
#define CLOSESOCKET closesocket
#else
#include <arpa/inet.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <unistd.h>
using socket_t = int;
#define INVALID_SOCKET (-1)
#define SOCKET_ERROR (-1)
#define CLOSESOCKET close
#endif

std::mutex outputMutex;
std::mt19937 rng(std::random_device{}());

enum class Move { Rock = 0, Paper = 1, Scissors = 2 };

std::string moveName(Move move) {
    if (move == Move::Rock) return "Камень";
    if (move == Move::Paper) return "Бумага";
    return "Ножницы";
}

std::string resultName(int result) {
    if (result > 0) return "Победа игрока 1";
    if (result < 0) return "Победа игрока 2";
    return "Ничья";
}

int compareMoves(Move a, Move b) {
    if (a == b) return 0;
    if ((a == Move::Rock && b == Move::Scissors) ||
        (a == Move::Scissors && b == Move::Paper) ||
        (a == Move::Paper && b == Move::Rock)) return 1;
    return -1;
}

Move randomMove() {
    std::uniform_int_distribution<int> dist(0, 2);
    return static_cast<Move>(dist(rng));
}

bool sendLine(socket_t socket, const std::string& text) {
    std::string data = text + "\n";
    const char* ptr = data.c_str();
    size_t left = data.size();
    while (left > 0) {
        int sent = send(socket, ptr, static_cast<int>(left), 0);
        if (sent <= 0) return false;
        ptr += sent;
        left -= static_cast<size_t>(sent);
    }
    return true;
}

bool receiveLine(socket_t socket, std::string& line) {
    line.clear();
    char ch;
    while (true) {
        int received = recv(socket, &ch, 1, 0);
        if (received <= 0) return false;
        if (ch == '\n') break;
        if (ch != '\r') line += ch;
        if (line.size() > 4096) return false;
    }
    return true;
}

bool receiveMove(socket_t socket, Move& move, std::string& action) {
    std::string line;
    if (!receiveLine(socket, line)) return false;
    std::istringstream input(line);
    std::string command;
    input >> command;
    if (command == "DRAW") { action = "DRAW"; return true; }
    if (command == "RESIGN") { action = "RESIGN"; return true; }
    if (command == "MOVE") {
        int value = -1;
        input >> value;
        if (value >= 1 && value <= 3) {
            move = static_cast<Move>(value - 1);
            action = "MOVE";
            return true;
        }
    }
    action = "INVALID";
    return true;
}

struct RoundStat {
    std::string first;
    std::string second;
    std::string result;
};

struct GameStat {
    std::string result;
    double seconds = 0;
    std::vector<RoundStat> rounds;
};

class MatchServer {
    int port = 54000;
    int mode = 1;
    int gamesCount = 3;
    socket_t listener = INVALID_SOCKET;
    socket_t players[2] = { INVALID_SOCKET, INVALID_SOCKET };
    std::array<int, 3> figureCounts{0, 0, 0};
    std::vector<GameStat> matchStats;

    void broadcast(const std::string& text) {
        for (auto s : players) if (s != INVALID_SOCKET) sendLine(s, text);
        std::lock_guard<std::mutex> lock(outputMutex);
        std::cout << text << std::endl;
    }

    bool sendToPlayer(int index, const std::string& text) {
        if (players[index] == INVALID_SOCKET) return false;
        return sendLine(players[index], text);
    }

    bool getHumanMove(int index, Move& move, std::string& action) {
        if (!sendToPlayer(index, "YOUR_TURN")) return false;
        return receiveMove(players[index], move, action);
    }

    Move getComputerMove() {
        return randomMove();
    }

    bool collectMoves(Move& first, Move& second, std::string& action, int round) {
        if (mode == 3) {
            first = getComputerMove();
            second = getComputerMove();
            return true;
        }

        if (mode == 1) {
            if (!getHumanMove(0, first, action)) return false;
            if (action != "MOVE") return true;
            second = getComputerMove();
            return true;
        }

        sendToPlayer(0, "YOUR_TURN");
        sendToPlayer(1, "YOUR_TURN");
        std::string action1, action2;
        bool ok1 = false, ok2 = false;
        std::thread t1([&] { ok1 = receiveMove(players[0], first, action1); });
        std::thread t2([&] { ok2 = receiveMove(players[1], second, action2); });
        t1.join();
        t2.join();
        if (!ok1 || !ok2) return false;
        if (action1 != "MOVE") { action = action1; return true; }
        if (action2 != "MOVE") { action = action2; return true; }
        return true;
    }

    std::string gameResult(int p1, int p2) {
        if (p1 > p2) return "Победа игрока 1";
        if (p2 > p1) return "Победа игрока 2";
        return "Ничья";
    }

    void finishGame(GameStat& stat, int p1, int p2, const std::string& forced = "") {
        stat.result = forced.empty() ? gameResult(p1, p2) : forced;
        stat.seconds = 0;
        broadcast("GAME_RESULT " + stat.result);
    }

    bool playGame(int gameNumber) {
        GameStat stat;
        int score1 = 0, score2 = 0;
        auto start = std::chrono::steady_clock::now();

        broadcast("GAME_START " + std::to_string(gameNumber) + " MODE " +
                  (mode == 1 ? "Человек-компьютер" : mode == 2 ? "Человек-человек" : "Компьютер-компьютер"));

        for (int round = 1; round <= 5; ++round) {
            broadcast("ROUND " + std::to_string(round) + " SCORE " +
                      std::to_string(score1) + ":" + std::to_string(score2));

            Move first = Move::Rock, second = Move::Rock;
            std::string action;
            if (!collectMoves(first, second, action, round)) return false;

            if (action == "DRAW") {
                finishGame(stat, score1, score2, "Ничья по предложению игрока");
                stat.seconds = std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count();
                matchStats.push_back(stat);
                return true;
            }
            if (action == "RESIGN") {
                finishGame(stat, score1, score2, "Поражение: игрок признал поражение");
                stat.seconds = std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count();
                matchStats.push_back(stat);
                return true;
            }
            if (action == "INVALID") {
                broadcast("INVALID_MOVE Повторите ход.");
                --round;
                continue;
            }

            ++figureCounts[static_cast<int>(first)];
            ++figureCounts[static_cast<int>(second)];
            int outcome = compareMoves(first, second);
            if (outcome > 0) ++score1;
            if (outcome < 0) ++score2;

            RoundStat roundStat{moveName(first), moveName(second), resultName(outcome)};
            stat.rounds.push_back(roundStat);

            std::string report = "ROUND_RESULT " + std::to_string(round) + " " +
                roundStat.first + " | " + roundStat.second + " | " + roundStat.result +
                " | Счёт " + std::to_string(score1) + ":" + std::to_string(score2);
            broadcast(report);
        }

        stat.seconds = std::chrono::duration<double>(std::chrono::steady_clock::now() - start).count();
        finishGame(stat, score1, score2);
        broadcast("GAME_DURATION " + std::to_string(stat.seconds) + " сек.");
        matchStats.push_back(stat);
        return true;
    }

    void printMatchSummary() {
        int wins1 = 0, wins2 = 0, draws = 0;
        broadcast("MATCH_SUMMARY");
        for (size_t i = 0; i < matchStats.size(); ++i) {
            const auto& game = matchStats[i];
            broadcast("Игра " + std::to_string(i + 1) + ": " + game.result +
                      ", длительность " + std::to_string(game.seconds) + " сек.");
            if (game.result.find("игрока 1") != std::string::npos) ++wins1;
            else if (game.result.find("игрока 2") != std::string::npos) ++wins2;
            else ++draws;
        }

        std::string matchResult = wins1 > wins2 ? "Победа игрока 1" :
                                 wins2 > wins1 ? "Победа игрока 2" : "Ничья";
        broadcast("РЕЗУЛЬТАТ МАТЧА: " + matchResult);
        const std::array<std::string, 3> names{"Камень", "Бумага", "Ножницы"};
        int maximum = *std::max_element(figureCounts.begin(), figureCounts.end());
        int minimum = *std::min_element(figureCounts.begin(), figureCounts.end());
        std::string popular, unpopular;
        for (int i = 0; i < 3; ++i) {
            if (figureCounts[i] == maximum) {
                if (!popular.empty()) popular += ", ";
                popular += names[i];
            }
            if (figureCounts[i] == minimum) {
                if (!unpopular.empty()) unpopular += ", ";
                unpopular += names[i];
            }
        }
        broadcast("Самая популярная фигура: " + popular + " (" + std::to_string(maximum) + ")");
        broadcast("Самая непопулярная фигура: " + unpopular + " (" + std::to_string(minimum) + ")");
        broadcast("MATCH_END");
    }

public:
    void run() {
#ifdef _WIN32
        WSADATA data;
        if (WSAStartup(MAKEWORD(2, 2), &data) != 0) {
            std::cerr << "Не удалось инициализировать Winsock." << std::endl;
            return;
        }
#endif
        std::cout << "СЕРВЕР «КАМЕНЬ-НОЖНИЦЫ-БУМАГА»" << std::endl;
        std::cout << "Режим: 1 — Человек-компьютер, 2 — Человек-человек, 3 — Компьютер-компьютер: ";
        std::cin >> mode;
        if (mode < 1 || mode > 3) mode = 1;
        std::cout << "Количество игр в матче [3]: ";
        std::cin >> gamesCount;
        if (gamesCount < 1) gamesCount = 3;
        std::cout << "Порт [54000]: ";
        int enteredPort;
        if (std::cin >> enteredPort && enteredPort > 0 && enteredPort <= 65535) port = enteredPort;

        if (mode != 3) {
            listener = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
            if (listener == INVALID_SOCKET) {
                std::cerr << "Ошибка создания сокета." << std::endl;
                return;
            }
            sockaddr_in address{};
            address.sin_family = AF_INET;
            address.sin_addr.s_addr = INADDR_ANY;
            address.sin_port = htons(static_cast<unsigned short>(port));

            if (bind(listener, reinterpret_cast<sockaddr*>(&address), sizeof(address)) == SOCKET_ERROR ||
                listen(listener, 2) == SOCKET_ERROR) {
                std::cerr << "Не удалось запустить сервер. Порт может быть занят." << std::endl;
                CLOSESOCKET(listener);
                return;
            }

            int needed = mode == 1 ? 1 : 2;
            std::cout << "Ожидание подключений игроков: " << needed << std::endl;
            for (int i = 0; i < needed; ++i) {
                players[i] = accept(listener, nullptr, nullptr);
                if (players[i] == INVALID_SOCKET) {
                    std::cerr << "Ошибка подключения клиента." << std::endl;
                    return;
                }
                sendToPlayer(i, "CONNECTED Игрок " + std::to_string(i + 1));
                std::cout << "Подключился игрок " << i + 1 << std::endl;
            }
            CLOSESOCKET(listener);
        }

        for (int game = 1; game <= gamesCount; ++game) {
            if (!playGame(game)) {
                broadcast("Соединение потеряно. Матч завершён.");
                break;
            }
        }

        printMatchSummary();
        for (auto& player : players) {
            if (player != INVALID_SOCKET) {
                sendLine(player, "DISCONNECT");
                CLOSESOCKET(player);
                player = INVALID_SOCKET;
            }
        }
#ifdef _WIN32
        WSACleanup();
#endif
    }
};

int main() {
    MatchServer server;
    server.run();
    return 0;
}
