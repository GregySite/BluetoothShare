using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace BluetoothShare
{
	public partial class MainWindow : Window
	{
		private bool isSharing = false;

		private WasapiLoopbackCapture? capture;
		private WasapiOut? sortie1;
		private WasapiOut? sortie2;
		private BufferedWaveProvider? buffer1;
		private BufferedWaveProvider? buffer2;
		private SampleChannel? volumeProvider1;
		private SampleChannel? volumeProvider2;

		public MainWindow()
		{
			InitializeComponent();
			ChargerLesListes();
		}

		// --- GESTION FENÊTRE (DÉPLACEMENT, FERMER, RÉDUIRE) ---

		private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
		{
			try { this.DragMove(); } catch { }
		}

		private void ButtonClose_Click(object sender, RoutedEventArgs e)
		{
			ArreterLePartage();
			this.Close();
		}

		// NOUVEAU : Fonction pour réduire la fenêtre
		private void ButtonMinimize_Click(object sender, RoutedEventArgs e)
		{
			this.WindowState = WindowState.Minimized;
		}
		// -----------------------

		private void ChargerLesListes()
		{
			try
			{
				var enumerator = new MMDeviceEnumerator();
				var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);

				ComboDevice1.Items.Clear();
				ComboDevice2.Items.Clear();

				foreach (var device in devices)
				{
					var item = new ComboItem { Text = device.FriendlyName, DeviceID = device.ID };
					ComboDevice1.Items.Add(item);
					ComboDevice2.Items.Add(item);
				}

				if (ComboDevice1.Items.Count > 0) ComboDevice1.SelectedIndex = 0;
				if (ComboDevice2.Items.Count > 0) ComboDevice2.SelectedIndex = 0;
			}
			catch { }
		}

		private void VolumeSlider1_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
		{
			if (volumeProvider1 != null) volumeProvider1.Volume = (float)VolumeSlider1.Value;
		}

		private void VolumeSlider2_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
		{
			if (volumeProvider2 != null) volumeProvider2.Volume = (float)VolumeSlider2.Value;
		}

		private void ComboDevice1_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (isSharing) ChangerSortie(1);
		}

		private void ComboDevice2_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (isSharing) ChangerSortie(2);
		}

		private void ChangerSortie(int numeroSortie)
		{
			try
			{
				ComboBox comboSource = (numeroSortie == 1) ? ComboDevice1 : ComboDevice2;
				ISampleProvider? sourceAudio = (numeroSortie == 1) ? volumeProvider1 : volumeProvider2;
				WasapiOut? ancienneSortie = (numeroSortie == 1) ? sortie1 : sortie2;

				if (sourceAudio == null) return;

				if (ancienneSortie != null)
				{
					ancienneSortie.Stop();
					ancienneSortie.Dispose();
				}

				var item = (ComboItem)comboSource.SelectedItem;
				if (item == null) return;

				var enumerator = new MMDeviceEnumerator();
				var newDevice = enumerator.GetDevice(item.DeviceID);

				var nouvelleSortie = new WasapiOut(newDevice, AudioClientShareMode.Shared, true, 100);
				nouvelleSortie.Init(sourceAudio);
				nouvelleSortie.Play();

				if (numeroSortie == 1) sortie1 = nouvelleSortie;
				else sortie2 = nouvelleSortie;
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine("HotSwap Error: " + ex.Message);
			}
		}

		private void ButtonStart_Click(object sender, RoutedEventArgs e)
		{
			if (isSharing) ArreterLePartage();
			else DemarrerLePartage();
		}

		private void DemarrerLePartage()
		{
			try
			{
				var item1 = (ComboItem)ComboDevice1.SelectedItem;
				var item2 = (ComboItem)ComboDevice2.SelectedItem;

				if (item1 == null || item2 == null)
				{
					MessageBox.Show("Please select devices first.");
					return;
				}

				// --- SÉCURITÉ ANTI-ÉCHO AMÉLIORÉE ---
				var enumerator = new MMDeviceEnumerator();
				// On récupère le périphérique qui joue le son actuellement (ex: YouTube)
				var defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

				// On vérifie SI l'un des deux choix est le même que la source
				// C'est ça qui provoquait ton écho !
				if (defaultDevice.ID == item1.DeviceID || defaultDevice.ID == item2.DeviceID)
				{
					MessageBox.Show("⚠️ FEEDBACK LOOP DETECTED!\n\n" +
									"You are trying to send audio to the same device you are capturing from.\n" +
									"1. Set Windows Output to 'Speakers'.\n" +
									"2. Select your Headphones in the app.\n\n" +
									"Don't select 'Speakers' in the app if Windows is already using them!");
					return;
				}
				// -------------------------------------

				capture = new WasapiLoopbackCapture();

				buffer1 = new BufferedWaveProvider(capture.WaveFormat) { DiscardOnBufferOverflow = true };
				buffer2 = new BufferedWaveProvider(capture.WaveFormat) { DiscardOnBufferOverflow = true };

				volumeProvider1 = new SampleChannel(buffer1, true);
				volumeProvider1.Volume = (float)VolumeSlider1.Value;

				volumeProvider2 = new SampleChannel(buffer2, true);
				volumeProvider2.Volume = (float)VolumeSlider2.Value;

				sortie1 = null;
				sortie2 = null;
				ChangerSortie(1);
				ChangerSortie(2);

				capture.DataAvailable += (s, args) =>
				{
					buffer1?.AddSamples(args.Buffer, 0, args.BytesRecorded);
					buffer2?.AddSamples(args.Buffer, 0, args.BytesRecorded);
				};

				capture.StartRecording();

				isSharing = true;
				BtnStart.Content = "Stop Streaming";
				BtnStart.Background = Brushes.OrangeRed;
			}
			catch (Exception ex)
			{
				MessageBox.Show("Start Error: " + ex.Message);
				ArreterLePartage();
			}
		}

		private void ArreterLePartage()
		{
			try
			{
				capture?.StopRecording(); capture?.Dispose(); capture = null;
				sortie1?.Stop(); sortie1?.Dispose(); sortie1 = null;
				sortie2?.Stop(); sortie2?.Dispose(); sortie2 = null;
				volumeProvider1 = null; volumeProvider2 = null;
			}
			catch { }
			finally
			{
				isSharing = false;
				BtnStart.Content = "Start Streaming";
				BtnStart.Background = new SolidColorBrush(Color.FromRgb(61, 155, 255));
			}
		}
	}

	public class ComboItem
	{
		public string? Text { get; set; }
		public string? DeviceID { get; set; }
		public override string ToString() { return Text ?? "Unknown Device"; }
	}
}