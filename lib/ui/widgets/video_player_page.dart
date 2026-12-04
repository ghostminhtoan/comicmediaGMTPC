import 'dart:async';

import 'package:flutter/material.dart';
import 'package:media_kit/media_kit.dart';
import 'package:media_kit_video/media_kit_video.dart';
import 'package:path/path.dart' as p;

import '../../core/theme.dart';
import '../../state/app_controller.dart';

class VideoPlayerPage extends StatefulWidget {
  final AppController controller;
  final String filePath;
  final int initialPositionMs;

  const VideoPlayerPage({
    super.key,
    required this.controller,
    required this.filePath,
    this.initialPositionMs = 0,
  });

  @override
  State<VideoPlayerPage> createState() => _VideoPlayerPageState();
}

class _VideoPlayerPageState extends State<VideoPlayerPage> {
  late final Player _player;
  late final VideoController _videoController;
  Duration _position = Duration.zero;
  Duration _duration = Duration.zero;
  bool _isPlaying = false;
  double _rate = 1.0;
  StreamSubscription<Duration>? _posSub;
  StreamSubscription<Duration>? _durSub;
  StreamSubscription<bool>? _playSub;

  @override
  void initState() {
    super.initState();
    _player = Player();
    _videoController = VideoController(_player);

    _posSub = _player.stream.position.listen((d) {
      if (mounted) setState(() => _position = d);
    });
    _durSub = _player.stream.duration.listen((d) {
      if (mounted) setState(() => _duration = d);
    });
    _playSub = _player.stream.playing.listen((playing) {
      if (mounted) setState(() => _isPlaying = playing);
    });

    _openMedia();
  }

  Future<void> _openMedia() async {
    await _player.open(Media(widget.filePath));
    widget.controller.recordVideoHistory(
      filePath: widget.filePath,
      positionMs: widget.initialPositionMs,
      durationMs: _duration.inMilliseconds,
    );
    if (widget.initialPositionMs > 0) {
      await Future<void>.delayed(const Duration(milliseconds: 350));
      await _player.seek(Duration(milliseconds: widget.initialPositionMs));
    }
  }

  @override
  void dispose() {
    widget.controller.recordVideoHistory(
      filePath: widget.filePath,
      positionMs: _position.inMilliseconds,
      durationMs: _duration.inMilliseconds,
    );
    _posSub?.cancel();
    _durSub?.cancel();
    _playSub?.cancel();
    _player.dispose();
    super.dispose();
  }

  String _fmt(Duration d) {
    final h = d.inHours;
    final m = (d.inMinutes % 60).toString().padLeft(2, '0');
    final s = (d.inSeconds % 60).toString().padLeft(2, '0');
    return h > 0 ? '$h:$m:$s' : '$m:$s';
  }

  Future<void> _addBookmark() async {
    final posMs = _position.inMilliseconds;
    await widget.controller.addVideoBookmark(
      filePath: widget.filePath,
      positionMs: posMs,
      note: 'Bookmark @ ${_fmt(_position)}',
    );
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text('🔖 Đã lưu Bookmark tại ${_fmt(_position)}')),
    );
  }

  @override
  Widget build(BuildContext context) {
    final title = p.basename(widget.filePath);
    final maxMs = _duration.inMilliseconds > 0 ? _duration.inMilliseconds.toDouble() : 1.0;
    final curMs = _position.inMilliseconds.toDouble().clamp(0.0, maxMs);

    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        title: Text(title, style: const TextStyle(fontSize: 14)),
        actions: [
          PopupMenuButton<double>(
            initialValue: _rate,
            onSelected: (r) {
              setState(() => _rate = r);
              _player.setRate(r);
            },
            itemBuilder: (_) => const [
              PopupMenuItem(value: 0.5, child: Text('0.5x')),
              PopupMenuItem(value: 1.0, child: Text('1.0x')),
              PopupMenuItem(value: 1.25, child: Text('1.25x')),
              PopupMenuItem(value: 1.5, child: Text('1.5x')),
              PopupMenuItem(value: 2.0, child: Text('2.0x')),
            ],
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 10),
              child: Center(
                child: Text('${_rate}x',
                    style: const TextStyle(color: AppColors.accent, fontWeight: FontWeight.bold)),
              ),
            ),
          ),
          IconButton(
            tooltip: 'Thêm Bookmark',
            icon: const Icon(Icons.bookmark_add, color: AppColors.accent),
            onPressed: _addBookmark,
          ),
        ],
      ),
      body: Column(
        children: [
          Expanded(
            child: Center(
              child: Video(controller: _videoController),
            ),
          ),
          Container(
            color: AppColors.bgSurface,
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            child: Column(
              children: [
                Slider(
                  min: 0,
                  max: maxMs,
                  value: curMs,
                  onChanged: (v) => _player.seek(Duration(milliseconds: v.round())),
                ),
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    Text(_fmt(_position), style: const TextStyle(fontSize: 12, color: AppColors.textMuted)),
                    Row(
                      children: [
                        IconButton(
                          icon: const Icon(Icons.replay_10),
                          onPressed: () => _player.seek(_position - const Duration(seconds: 10)),
                        ),
                        IconButton(
                          iconSize: 34,
                          icon: Icon(
                            _isPlaying ? Icons.pause_circle_filled : Icons.play_circle_filled,
                            color: AppColors.accent,
                          ),
                          onPressed: _player.playOrPause,
                        ),
                        IconButton(
                          icon: const Icon(Icons.forward_10),
                          onPressed: () => _player.seek(_position + const Duration(seconds: 10)),
                        ),
                      ],
                    ),
                    Text(_fmt(_duration), style: const TextStyle(fontSize: 12, color: AppColors.textMuted)),
                  ],
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
