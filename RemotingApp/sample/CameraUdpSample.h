#pragma once
#include <string>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Networking.h>
#include <winrt/Windows.Networking.Sockets.h>
#include <winrt/Windows.Storage.Streams.h>

struct CameraUdpSample
{
    CameraUdpSample() = default;

    winrt::Windows::Foundation::IAsyncAction CaptureOneFrameAndSend(
        winrt::hstring const& host
        , uint16_t port);

};
