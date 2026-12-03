using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DeskMate.Desktop
{
    public partial class MainWindow : Window
    {
        private static readonly HttpClient Http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5280/") };
        private bool _sending;

        public MainWindow() { InitializeComponent(); }

        private async void Send_Click(object sender, RoutedEventArgs e) { await SendPromptAsync(); }

        private async void PromptBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                await SendPromptAsync();
            }
        }

        private async Task SendPromptAsync()
        {
            var prompt = PromptBox.Text.Trim();
            if (_sending || prompt.Length == 0) return;
            _sending = true;
            PromptBox.Clear();
            AddMessage("You", prompt, "#EEF0FF");
            var reply = AddMessage("DeskMate", "Thinking…", "#F4F5F8");
            try
            {
                var requestSerializer = new DataContractJsonSerializer(typeof(ChatRequest));
                using (var stream = new MemoryStream())
                {
                    requestSerializer.WriteObject(stream, new ChatRequest { Message = prompt });
                    stream.Position = 0;
                    using (var body = new StreamContent(stream))
                    {
                        body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                        using (var response = await Http.PostAsync("chat", body))
                        {
                            var jsonStream = await response.Content.ReadAsStreamAsync();
                            if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
                            var responseSerializer = new DataContractJsonSerializer(typeof(ChatResponse));
                            var result = (ChatResponse)responseSerializer.ReadObject(jsonStream);
                            reply.Text = result.Reply ?? string.Empty;
                        }
                    }
                }
            }
            catch (Exception ex) { reply.Text = "Could not reach the DeskMate service. Start DeskMate.Service and try again.\n\n" + ex.Message; }
            finally { _sending = false; }
        }

        private TextBlock AddMessage(string speaker, string text, string background)
        {
            var card = new Border { Background = (Brush)new BrushConverter().ConvertFromString(background), CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Margin = new Thickness(0, 6, 0, 8) };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = speaker, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(72, 81, 113)), Margin = new Thickness(0, 0, 0, 5) });
            var message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(39, 43, 57)) };
            stack.Children.Add(message); card.Child = stack; MessagesPanel.Children.Add(card);
            return message;
        }

        private void NewChat_Click(object sender, RoutedEventArgs e)
        {
            MessagesPanel.Children.Clear();
            MessagesPanel.Children.Add(new TextBlock { Text = "New chat", FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(37, 42, 58)), Margin = new Thickness(0, 8, 0, 8) });
        }

        private void ConversationList_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

        [DataContract]
        private sealed class ChatRequest
        {
            [DataMember(Name = "message")]
            public string Message { get; set; }
        }

        [DataContract]
        private sealed class ChatResponse
        {
            [DataMember(Name = "reply")]
            public string Reply { get; set; }
        }
    }
}
