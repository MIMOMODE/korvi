namespace Korvi;

// Keep the native protocol free of URLs, paths, host responses and exception text.
// Codes are translated by the extension. Local dialogs use the longer advice.
static class ErrorAdvice
{
    internal const string FileIndex="Korvi.InputIndex";
    internal static string Code(Exception error)=>error switch{
        HostPageException=>"Host",
        HttpRequestException {StatusCode:null} or OperationCanceledException=>"Network",
        HttpRequestException=>"Host",
        FileNotFoundException=>"MissingTorrent",
        UnauthorizedAccessException or IOException=>"Disk",
        InvalidDataException=>error.Message switch{
            "Missing filename" or "Unsafe filename"=>"FileName",
            "Executable or unsupported file. Choose a data archive."=>"FileType",
            "Missing source"=>"MissingSource",
            "Duplicate filename" or "Duplicate capture"=>"Duplicate",
            "Only public HTTPS links are accepted" or "Unexpected mirror"=>"InvalidLink",
            "Unresolved tracker"=>"Network",
            "No torrent peers"=>"NoPeers",
            "Unsafe tracker" or "Private tracker refused" or "Unsafe torrent member" or
            "Unsafe or duplicate torrent member" or "Duplicate torrent member" or "Unsafe torrent path" or
            "Excessive tracker count" or "Unsupported torrent or web seed"=>"UnsafeTorrent",
            "Missing or invalid cached metadata" or "Only recent downloads in the Downloads folder can be imported" or
            "Browser download changed" or "Local metadata missing. Reimport the torrent."=>"MissingTorrent",
            "Invalid batch" or "Automatic torrent requires a single source"=>"InvalidBatch",
            "Remove completed transfers first" or "Remove old transfers first"=>"QueueFull",
            "SHA-256 mismatch" or "Invalid SHA-256" or "The remote file changed" or
            "Unexpected executable or web page" or "Wrong file length" or "Oversized response"=>"Integrity",
            "The host returned a page or executable" or "Unexpected HTTP response" or "Too many redirects" or
            "Host returned an inconsistent byte range"=>"Host",
            "Destination already exists" or "Linked directory refused" or
            "Choose a folder on a local drive." or "Choose a folder without directory links."=>"Disk",
            "Invalid magnet" or "Expected .torrent" or "Invalid torrent metadata" or
            "Expected a torrent under 8 MiB" or "Metadata too large" or "Torrent metadata too large" or
            "Metadata response too large" or "Invalid torrent identity" or "Invalid browser torrent request" or
            "Unrecognized torrent link" or "Invalid automatic torrent request"=>"InvalidTorrent",
            var s when s.Contains("mismatch",StringComparison.OrdinalIgnoreCase) ||
                s.Contains("does not match",StringComparison.OrdinalIgnoreCase) ||
                s.Contains("repack",StringComparison.OrdinalIgnoreCase) ||
                s is "No recognized game data in torrent" or "Wrong client for the article" or
                     "Unexpected client archive" or "Missing client volume" or "Ambiguous pending transfer"=>"TorrentMismatch",
            _=>"Unknown"
        },
        _=>"Unknown"
    };

    public static string Explain(Exception error){
        if(error is MediaError)return error.Message;
        if(error is HostPageException)return "The host sent a web page instead of a file. Refresh the link in Korvi.";
        if(error is HttpRequestException {StatusCode:{} status}){
            string advice=(int)status switch{
                401 or 403=>"Access denied or link expired. Refresh the links in Korvi.",
                404 or 410=>"File no longer available at this address. Check another source.",
                429=>"The host limits requests. Wait before retrying or reduce simultaneous files in Settings.",
                >=500=>"Host unavailable. Retry later or choose another source.",
                _=>"The host rejected the request. Check the file link and try again."
            };
            return $"HTTP {(int)status}. {advice}";
        }
        if(error is InvalidDataException){
            switch(error.Message){
                case "Unexpected HTTP response":return "The server did not send the file. Wait until it is ready or choose a direct link.";
                case "Protected stream":return "This stream is protected. Use the provider’s own offline option.";
                case "Live stream":return "Live streams cannot be saved here. Choose a finished video.";
                case "Invalid stream manifest":return "The server did not return a supported playlist. Copy the direct HLS or DASH link.";
                case "Stream checkpoint damaged":return "The saved segment list is damaged. Keep the original files and inspect this media link again in a new folder.";
                case "Stream duration mismatch":return "The combined tracks have different lengths. Try another track or video quality.";
                case "Stream changed":return "The playlist changed. Existing pieces were kept separate. Inspect a new copy of the link.";
                case "Unsupported stream":return "This stream format is not supported. Choose a direct media file.";
                case "Stream selection unavailable":return "The chosen track is no longer offered. Inspect the link again.";
                case "Duplicate capture":return "This download is already in the queue. Open the existing file to check its status.";
                case "Missing filename":return "Enter a file name with its extension, such as archive.part001.rar.";
                case "Unsafe filename":return "Use a Windows file name up to 200 characters, without a path, reserved name or trailing dot.";
                case "Invalid magnet":return "Paste the complete magnet link including its torrent identifier (xt).";
                case "Unsafe torrent path":return "A torrent path is invalid on Windows or could leave the download folder. Choose a different torrent.";
                case "Unsafe torrent member":{
                    if(error.Data["Korvi.BlockedMember"] is not string file)
                        return "The torrent lists a blocked file type. Choose another torrent.";
                    var kind=Path.GetExtension(file).ToLowerInvariant() switch{
                        ".lnk" or ".url"=>"shortcut",
                        ".cmd" or ".bat" or ".ps1" or ".vbs" or ".js" or ".jse" or ".vbe" or ".hta" or ".wsf" or ".wsh"=>"script",
                        ".reg"=>"registry file",
                        _=>"executable or disguised file"
                    };
                    return $"Korvi blocked the {kind} “{file}” in this torrent. The file type triggered this check. Choose a torrent without that file.";
                }
                case "Duplicate torrent member":return "Two entries would overwrite the same Windows path. Choose another torrent.";
                case "Unsafe tracker":case "Private tracker refused":return "A tracker address is invalid or points to a private network. Use a torrent with public trackers.";
                case "Unresolved tracker":return "A tracker address could not be resolved. Check your connection or use another torrent.";
                case "Excessive tracker count":return "The torrent lists over 64 trackers. Choose a smaller tracker list.";
                case "Unsupported torrent or web seed":return "Torrents need 1–50,000 files, up to 1 TiB of data and no embedded HTTP seeds.";
                case "Destination already exists":return "A different file already uses this name. Check the folder before retrying.";
                case "SHA-256 mismatch":return "SHA-256 check failed. Check the expected hash and use a trusted source.";
                case "Unexpected executable or web page":return "The response looks like a program or a web page. Use a direct data file link.";
                case "The remote file changed":return "The file changed during transfer. Refresh the link and verify the source.";
                case "The host returned a page or executable":return "The host returned a page or an unsupported file type. Refresh the direct link.";
                case "Host returned an inconsistent byte range":return "The host sent a different part of the file. Retry with one connection or try another host.";
            }
        }
        return Code(error) switch{
            "FileType"=>"Choose a supported data file, such as ZIP, RAR, ISO, MP4 or PDF. Programs, scripts and disguised extensions are blocked.",
            "MissingSource"=>"No usable file link. Refresh the selected links in the extension.",
            "Duplicate"=>"Two files have the same Windows name. Select only one copy.",
            "InvalidLink"=>"Use a direct public HTTPS address without embedded credentials or a custom port.",
            "InvalidTorrent"=>"Open a valid .torrent file up to 8 MiB, or paste a full magnet link. A web page cannot be imported as a torrent.",
            "UnsafeTorrent"=>"The torrent contains a blocked path, shortcut or script. Choose a different source.",
            "TorrentMismatch"=>"The torrent identity or file list does not match the selected release. Check its title and version.",
            "MissingTorrent"=>"The torrent file is missing or changed. Choose Open torrent and select the original .torrent file.",
            "Host"=>"The host did not return the requested file. Refresh the link or try another host.",
            "NoPeers"=>"No peers supplied metadata. Check availability or open a matching .torrent file.",
            "Disk"=>"Check free space, folder access and whether another program is using this file.",
            "QueueFull"=>"The queue holds up to 8,000 files. Remove completed entries and try again.",
            "InvalidBatch"=>"Send 1–3,000 files with a valid batch ID and a title up to 350 characters.",
            "Integrity"=>"The file did not match the expected data. Verify the source before retrying.",
            "Network"=>"Connection interrupted or timed out. Check the network and retry.",
            _=>"Could not process this transfer. Check the source and download folder, then retry."
        };
    }
}
