#pragma once

#include <atomic>
#include <string>

#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Media.Capture.h>
#include <winrt/Windows.Media.Capture.Frames.h>
#include <winrt/Windows.Graphics.Imaging.h>
#include <winrt/Windows.Networking.Sockets.h>
#include <winrt/Windows.System.Threading.h>
#include <winrt/windows.perception.spatial.preview.h>

using namespace winrt;
using namespace winrt::Windows::Perception;
using namespace winrt::Windows::Perception::Spatial;
using namespace winrt::Windows::Perception::Spatial::Preview;

class CameraStreamer
{
public:
    CameraStreamer(std::wstring const& remoteHost, uint16_t remotePort);

    winrt::Windows::Foundation::IAsyncAction StartAsync();
    winrt::Windows::Foundation::IAsyncAction StopAsync();

    void SetAttachedFrameOfReference(
        winrt::Windows::Perception::Spatial::SpatialLocator const& attached);

private:
    winrt::Windows::Perception::Spatial::SpatialCoordinateSystem m_referenceCS{ nullptr };
    void OnFrameArrived(
        winrt::Windows::Media::Capture::Frames::MediaFrameReader const& sender,
        winrt::Windows::Media::Capture::Frames::MediaFrameArrivedEventArgs const& args);

    winrt::fire_and_forget SendFrameAsync(
        winrt::Windows::Graphics::Imaging::SoftwareBitmap bitmap,
        winrt::Windows::Foundation::Numerics::float4x4 transform);

    // Media
    winrt::Windows::Media::Capture::MediaCapture m_mediaCapture{ nullptr };
    winrt::Windows::Media::Capture::Frames::MediaFrameReader m_frameReader{ nullptr };

    std::atomic<bool> m_running{ false };
    std::atomic<uint32_t> m_frameCounter{ 0 };   // for fragmentation frame IDs

    // UDP
    std::wstring m_remoteHost;
    uint16_t     m_remotePort = 0;
    winrt::Windows::Networking::Sockets::DatagramSocket m_socket{ nullptr };
};