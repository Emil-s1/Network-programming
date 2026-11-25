#include <iostream>
#include <string>
#include <sstream>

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

int main() {
#ifdef _WIN32
    WSADATA data;
    if (WSAStartup(MAKEWORD(2, 2), &data) != 0) {
        std::cout << "Ошибка Winsock." << std::endl;
        return 1;
    }
#endif
    std::string host;
    int port = 54000;
    std::cout << "КЛИЕНТ «КАМЕНЬ-НОЖНИЦЫ-БУМАГА»" << std::endl;
    std::cout << "IP сервера [127.0.0.1]: ";
    std::getline(std::cin, host);
    if (host.empty()) host = "127.0.0.1";
    std::cout << "Порт [54000]: ";
    std::string portText;
    std::getline(std::cin, portText);
    if (!portText.empty()) {
        try { port = std::stoi(portText); } catch (...) {}
    }

    socket_t connection = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (connection == INVALID_SOCKET) {
        std::cout << "Не удалось создать сокет." << std::endl;
        return 1;
    }

    sockaddr_in address{};
    address.sin_family = AF_INET;
    address.sin_port = htons(static_cast<unsigned short>(port));
    if (inet_pton(AF_INET, host.c_str(), &address.sin_addr) != 1 ||
        connect(connection, reinterpret_cast<sockaddr*>(&address), sizeof(address)) == SOCKET_ERROR) {
        std::cout << "Не удалось подключиться к серверу." << std::endl;
        CLOSESOCKET(connection);
#ifdef _WIN32
        WSACleanup();
#endif
        return 1;
    }

    std::cout << "Подключение установлено." << std::endl;
    std::string message;
    while (receiveLine(connection, message)) {
        if (message == "YOUR_TURN") {
            std::cout << "Ваш ход: 1 — Камень, 2 — Бумага, 3 — Ножницы" << std::endl;
            std::cout << "Введите номер, DRAW — предложить ничью, RESIGN — признать поражение: ";
            std::string input;
            std::getline(std::cin, input);
            if (input == "DRAW" || input == "draw") {
                sendLine(connection, "DRAW");
            } else if (input == "RESIGN" || input == "resign") {
                sendLine(connection, "RESIGN");
            } else {
                try {
                    int move = std::stoi(input);
                    if (move < 1 || move > 3) move = 0;
                    sendLine(connection, "MOVE " + std::to_string(move));
                } catch (...) {
                    sendLine(connection, "MOVE 0");
                }
            }
        } else if (message == "DISCONNECT") {
            std::cout << "Сервер завершил игру. Отключение." << std::endl;
            break;
        } else {
            std::cout << message << std::endl;
        }
    }

    CLOSESOCKET(connection);
#ifdef _WIN32
    WSACleanup();
#endif
    return 0;
}
