using System;
using System.IO;
using System.Media;

namespace EyeGuard.Core
{
    /// <summary>
    /// 播放预生成的休息提醒语音。语音只是全屏时的补充提醒，加载或播放失败时静默跳过。
    /// </summary>
    public class VoiceReminderPlayer : IDisposable
    {
        private const string RestReminderResourceName = "EyeGuard.rest-reminder.wav";

        private Stream? _audioStream;
        private SoundPlayer? _soundPlayer;

        public VoiceReminderPlayer()
        {
            try
            {
                _audioStream = typeof(VoiceReminderPlayer).Assembly.GetManifestResourceStream(RestReminderResourceName);
                if (_audioStream != null)
                {
                    _soundPlayer = new SoundPlayer(_audioStream);
                }
            }
            catch
            {
                Dispose();
            }
        }

        public void PlayRestReminder()
        {
            try
            {
                _soundPlayer?.Play();
            }
            catch
            {
                // 没有音频设备或播放失败时保持静默，不影响计时和黑屏流程。
            }
        }

        public void Dispose()
        {
            try
            {
                _soundPlayer?.Stop();
            }
            catch
            {
                // 退出时忽略音频释放异常。
            }

            _soundPlayer?.Dispose();
            _soundPlayer = null;
            _audioStream?.Dispose();
            _audioStream = null;
        }
    }
}
