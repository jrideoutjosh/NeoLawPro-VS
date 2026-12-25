using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Threading.Tasks;

namespace MatrX.Views
{
    /// <summary>
    /// Interaction logic for AnimatedSplashScreen.xaml
    /// </summary>
    public partial class AnimatedSplashScreen : Window
    {
        private readonly string[] _loadingMessages = new string[]
        {
            "Initializing Communications Framework...",
            "Loading Office Database...",
            "Preparing Message Templates...",
            "Configuring User Profiles...",
            "Optimizing Workflow Engine...",
            "Securing Communication Channels..."
        };
        
        private int _currentMessageIndex = 0;
        private bool _isClosing = false;
        
        public AnimatedSplashScreen()
        {
            InitializeComponent();
        }
        
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // Start all animations
            StartAnimations();
            
            // Change loading message periodically
            StartLoadingMessageCycle();
            
            // Simulate loading process
            SimulateLoading();
        }
        
        private void StartAnimations()
        {
            try
            {
                // Start title animations
                Storyboard titleAnimation = (Storyboard)FindResource("TitleAnimation");
                titleAnimation.Begin();
                
                Storyboard subtitleAnimation = (Storyboard)FindResource("SubtitleAnimation");
                subtitleAnimation.Begin();
                
                // Start logo animation
                Storyboard logoAnimation = (Storyboard)FindResource("LogoAnimation");
                logoAnimation.Begin();
                
                // Start progress animation
                Storyboard progressAnimation = (Storyboard)FindResource("ProgressAnimation");
                progressAnimation.Begin();
                
                // Start loading text animation
                Storyboard loadingTextAnimation = (Storyboard)FindResource("LoadingTextAnimation");
                loadingTextAnimation.Begin();
                
                // Start background animations
                AnimateBackgroundElements();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error starting animations: {ex.Message}");
            }
        }
        
        private void AnimateBackgroundElements()
        {
            try
            {
                // Create subtle pulse animation for background element 1
                var pulseAnimation1 = new DoubleAnimationUsingKeyFrames
                {
                    Duration = new Duration(TimeSpan.FromSeconds(12)),
                    RepeatBehavior = RepeatBehavior.Forever
                };
                
                pulseAnimation1.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0.0)));
                pulseAnimation1.KeyFrames.Add(new EasingDoubleKeyFrame(1.2, KeyTime.FromPercent(0.5)) 
                { 
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } 
                });
                pulseAnimation1.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1.0)) 
                { 
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } 
                });
                
                BackgroundAnimation1Scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulseAnimation1);
                BackgroundAnimation1Scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulseAnimation1.Clone());
                
                // Create subtle pulse animation for background element 2 (with different timing)
                var pulseAnimation2 = new DoubleAnimationUsingKeyFrames
                {
                    Duration = new Duration(TimeSpan.FromSeconds(15)),
                    RepeatBehavior = RepeatBehavior.Forever
                };
                
                pulseAnimation2.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0.0)));
                pulseAnimation2.KeyFrames.Add(new EasingDoubleKeyFrame(1.15, KeyTime.FromPercent(0.5)) 
                { 
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } 
                });
                pulseAnimation2.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1.0)) 
                { 
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } 
                });
                
                BackgroundAnimation2Scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulseAnimation2);
                BackgroundAnimation2Scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulseAnimation2.Clone());
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error animating background: {ex.Message}");
            }
        }
        
        private async void StartLoadingMessageCycle()
        {
            while (!_isClosing)
            {
                try
                {
                    // Update the message
                    LoadingText.Text = _loadingMessages[_currentMessageIndex];
                    
                    // Increment index
                    _currentMessageIndex = (_currentMessageIndex + 1) % _loadingMessages.Length;
                    
                    // Wait before changing
                    await Task.Delay(1200);
                }
                catch
                {
                    // Ignore exceptions during shutdown
                    if (!_isClosing)
                        throw;
                }
            }
        }
        
        private async void SimulateLoading()
        {
            // Shorter loading time for better user experience
            await Task.Delay(2000);
            
            try
            {
                // After loading completes, move to login screen
                Application.Current.Dispatcher.Invoke(() =>
                {
                    _isClosing = true;
                    
                    var loginWindow = new LoginView();
                    loginWindow.Show();
                    
                    // Close the splash screen
                    this.Close();
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error transitioning to login: {ex.Message}");
            }
        }
    }
}
