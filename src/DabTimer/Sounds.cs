using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DabTimer
{
    internal sealed partial class Dashboard
    {
        private int previewIndex = -1;
        private int Level { get { return settings.Muted ? 0 : settings.Volume; } }

        private void SetupAudio()
        {
            audio.Error += ShowMessage;
            audio.Ended += delegate
            {
                SetPreview(-1);
                if (waitingToClose && !disposed) exitTick.Start();
            };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                Click("Play" + i, () => PreviewSound(index));
                Click("Pick" + i, () => OpenPicker(index));
                Click("Import" + i, () => Import(index));
                UpdateSound(i);
            }

            var slider = Find<Slider>("Volume");
            slider.Value = settings.Volume;
            slider.ValueChanged += delegate
            {
                settings.Volume = (int)slider.Value;
                settings.Muted = false;
                UpdateVolume();
                saveTick.Stop();
                saveTick.Start();
            };
            Click("Mute", () => { settings.Muted = !settings.Muted; UpdateVolume(); Save(); });
            UpdateVolume();
        }

        private void UpdateVolume()
        {
            audio.SetVolume(Level);
            Label("Percent").Text = settings.Muted ? "Muted" : settings.Volume + "%";
            string speaker = "M2,8 H6 L12,3 V19 L6,14 H2 Z ";
            Find<Path>("SpeakerIcon").Data = Geometry.Parse(speaker + (Level == 0 ?
                "M15,8 L21,14 M21,8 L15,14" : "M15,7 Q19,11 15,15 M18,4 Q25,11 18,18"));
        }

        private string Sound(int index)
        {
            return index == 0 ? settings.HeatSound : index == 1 ? settings.FinishSound : settings.CompleteSound;
        }

        private void UpdateSound(int index)
        {
            string id = Sound(index);
            Label("Sound" + index).Text = audio.DisplayName(id);
            Btn("Play" + index).IsEnabled = id != "off";
        }

        private void SelectSound(int index, string id)
        {
            if (previewIndex >= 0) StopAudio();
            if (index == 0) settings.HeatSound = id;
            else if (index == 1) settings.FinishSound = id;
            else settings.CompleteSound = id;
            UpdateSound(index);
            Save();
        }

        private void OpenPicker(int index)
        {
            var button = Btn("Pick" + index);
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom,
                MinWidth = 225, MaxHeight = 335, Background = Brush("#202733"), Foreground = Brushes.White,
                BorderBrush = Brush("#3E4B5B"), FontFamily = Window.FontFamily, FontSize = 14 };
            var choices = new List<string> { "heat", "finish", "complete", "off" };
            choices.AddRange(audio.CustomSounds());
            foreach (string id in choices)
            {
                string selection = id;
                var item = new MenuItem { Header = new TextBlock { Text = audio.DisplayName(id),
                    MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis },
                    IsChecked = id == Sound(index), Padding = new Thickness(7, 6, 12, 6) };
                item.Click += delegate { SelectSound(index, selection); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var browse = new MenuItem { Header = "Add a sound…", Padding = new Thickness(7, 6, 12, 6) };
            browse.Click += delegate { Import(index); };
            menu.Items.Add(browse);
            menu.IsOpen = true;
        }

        private void Import(int index)
        {
            CancelExit();
            if (previewIndex >= 0) StopAudio();
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose an alert sound", Filter = "Audio files (*.wav, *.mp3)|*.wav;*.mp3",
                CheckFileExists = true, Multiselect = false
            };
            if (dialog.ShowDialog(Window) != true || disposed) return;
            try { SelectSound(index, audio.Import(dialog.FileName)); }
            catch (Exception error) { ShowMessage(error.Message); }
        }

        private void SetPreview(int index)
        {
            previewIndex = index;
            for (int i = 0; i < 3; ++i)
                Find<Path>("PlayIcon" + i).Data = Geometry.Parse(i == index ? "M0,1 H13 V14 H0Z" : "M1,0 L13,7 1,14Z");
        }

        private void StopAudio()
        {
            audio.Stop();
            SetPreview(-1);
        }

        private void PreviewSound(int index)
        {
            CancelExit();
            if (previewIndex == index) { StopAudio(); return; }
            if (Level == 0) { ShowMessage("Unmute and raise the volume to preview."); return; }
            SetPreview(index);
            audio.Play(Sound(index), Level);
        }

        private void Cue(int index)
        {
            SetPreview(-1);
            audio.Play(Sound(index), Level);
        }
    }
}
