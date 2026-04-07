#pragma once
#include <string>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Networking.h>
#include <winrt/Windows.Networking.Sockets.h>
#include <winrt/Windows.Storage.Streams.h>

struct UDPServer
{
    UDPServer() = default;

    // Start server (bind 1337) and client (bind 1336), then have client send "Hello, World!" to server.
    winrt::Windows::Foundation::IAsyncAction StartAsync();

    winrt::Windows::Foundation::IAsyncAction SendAsync(
        std::wstring_view message,
        std::wstring_view host = L"127.0.0.1",
        std::wstring_view port = L"1337");

private:
    winrt::Windows::Networking::Sockets::DatagramSocket m_server{};
    winrt::Windows::Networking::Sockets::DatagramSocket m_client{};

    winrt::fire_and_forget OnServerMessage(
        winrt::Windows::Networking::Sockets::DatagramSocket sender,
        winrt::Windows::Networking::Sockets::DatagramSocketMessageReceivedEventArgs args);

    winrt::fire_and_forget OnClientMessage(
        winrt::Windows::Networking::Sockets::DatagramSocket sender,
        winrt::Windows::Networking::Sockets::DatagramSocketMessageReceivedEventArgs args);

    void Log(std::wstring const& s);
};
