using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MatrX.Controls
{
    /// <summary>
    /// Interaction logic for UserInitialsControl.xaml
    /// </summary>
    public partial class UserInitialsControl : UserControl
    {
        #region Dependency Properties
        
        public static readonly DependencyProperty InitialsProperty =
            DependencyProperty.Register("Initials", typeof(string), typeof(UserInitialsControl), new PropertyMetadata(string.Empty));
        
        public static readonly DependencyProperty ColorSeedProperty =
            DependencyProperty.Register("ColorSeed", typeof(string), typeof(UserInitialsControl), new PropertyMetadata(string.Empty));
        
        public static new readonly DependencyProperty BorderBrushProperty =
            DependencyProperty.Register("BorderBrush", typeof(Brush), typeof(UserInitialsControl), new PropertyMetadata(Brushes.Transparent));
        
        public static new readonly DependencyProperty BorderThicknessProperty =
            DependencyProperty.Register("BorderThickness", typeof(double), typeof(UserInitialsControl), new PropertyMetadata(0.0));
        
        public static readonly DependencyProperty AvatarSourceProperty =
            DependencyProperty.Register("AvatarSource", typeof(ImageSource), typeof(UserInitialsControl), 
                new PropertyMetadata(null, OnAvatarSourceChanged));
        
        public static readonly DependencyProperty AvatarPathProperty =
            DependencyProperty.Register("AvatarPath", typeof(string), typeof(UserInitialsControl), 
                new PropertyMetadata(string.Empty, OnAvatarPathChanged));
        
        #endregion
        
        #region Public Properties
        
        /// <summary>
        /// Gets or sets the initials to display
        /// </summary>
        public string Initials
        {
            get { return (string)GetValue(InitialsProperty); }
            set { SetValue(InitialsProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets the color seed for the background
        /// </summary>
        public string ColorSeed
        {
            get { return (string)GetValue(ColorSeedProperty); }
            set { SetValue(ColorSeedProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets the border brush
        /// </summary>
        public new Brush BorderBrush
        {
            get { return (Brush)GetValue(BorderBrushProperty); }
            set { SetValue(BorderBrushProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets the border thickness
        /// </summary>
        public new double BorderThickness
        {
            get { return (double)GetValue(BorderThicknessProperty); }
            set { SetValue(BorderThicknessProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets the avatar image source
        /// </summary>
        public ImageSource AvatarSource
        {
            get { return (ImageSource)GetValue(AvatarSourceProperty); }
            set { SetValue(AvatarSourceProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets the path to the avatar image
        /// </summary>
        public string AvatarPath
        {
            get { return (string)GetValue(AvatarPathProperty); }
            set { SetValue(AvatarPathProperty, value); }
        }
        
        /// <summary>
        /// Gets whether the control has an avatar
        /// </summary>
        public bool HasAvatar => AvatarSource != null;
        
        #endregion
        
        /// <summary>
        /// Initializes a new instance of the UserInitialsControl class
        /// </summary>
        public UserInitialsControl()
        {
            InitializeComponent();
        }
        
        #region Property Change Handlers
        
        private static void OnAvatarSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is UserInitialsControl control)
            {
                control.UpdateVisibility();
            }
        }
        
        private static void OnAvatarPathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is UserInitialsControl control && !string.IsNullOrEmpty(control.AvatarPath))
            {
                try
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri(control.AvatarPath, UriKind.RelativeOrAbsolute);
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.EndInit();
                    control.AvatarSource = bitmap;
                }
                catch (Exception)
                {
                    // If loading fails, clear the source
                    control.AvatarSource = null;
                }
            }
        }
        
        private void UpdateVisibility()
        {
            // Update the visibility based on whether we have an avatar
            if (HasAvatar)
            {
                AvatarImage.Visibility = Visibility.Visible;
                InitialsText.Visibility = Visibility.Collapsed;
            }
            else
            {
                AvatarImage.Visibility = Visibility.Collapsed;
                InitialsText.Visibility = Visibility.Visible;
            }
        }
        
        #endregion
    }
}
