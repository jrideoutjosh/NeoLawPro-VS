using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MatrX.Controls
{
    /// <summary>
    /// Interaction logic for TimerWidgetControl.xaml
    /// </summary>
    public partial class TimerWidgetControl : UserControl
    {
        #region Dependency Properties
        
        public static readonly DependencyProperty DescriptionProperty =
            DependencyProperty.Register("Description", typeof(string), typeof(TimerWidgetControl), new PropertyMetadata("Task Timer"));
        
        public static readonly DependencyProperty TimeElapsedProperty =
            DependencyProperty.Register("TimeElapsed", typeof(TimeSpan), typeof(TimerWidgetControl), 
                new PropertyMetadata(TimeSpan.Zero, OnTimeElapsedChanged));
        
        public static readonly DependencyProperty IsRunningProperty =
            DependencyProperty.Register("IsRunning", typeof(bool), typeof(TimerWidgetControl), 
                new PropertyMetadata(false, OnIsRunningChanged));
        
        public static readonly DependencyProperty AutoStartProperty =
            DependencyProperty.Register("AutoStart", typeof(bool), typeof(TimerWidgetControl), new PropertyMetadata(false));
        
        public static readonly DependencyProperty TimeFormatProperty =
            DependencyProperty.Register("TimeFormat", typeof(string), typeof(TimerWidgetControl), 
                new PropertyMetadata("hh\\:mm\\:ss", OnTimeFormatChanged));
        
        #endregion
        
        #region Public Properties
        
        /// <summary>
        /// Gets or sets the description of the task being timed
        /// </summary>
        public string Description
        {
            get { return (string)GetValue(DescriptionProperty); }
            set { SetValue(DescriptionProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets the elapsed time
        /// </summary>
        public TimeSpan TimeElapsed
        {
            get { return (TimeSpan)GetValue(TimeElapsedProperty); }
            set { SetValue(TimeElapsedProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets whether the timer is running
        /// </summary>
        public bool IsRunning
        {
            get { return (bool)GetValue(IsRunningProperty); }
            set { SetValue(IsRunningProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets whether the timer should automatically start
        /// </summary>
        public bool AutoStart
        {
            get { return (bool)GetValue(AutoStartProperty); }
            set { SetValue(AutoStartProperty, value); }
        }
        
        /// <summary>
        /// Gets or sets the time format string
        /// </summary>
        public string TimeFormat
        {
            get { return (string)GetValue(TimeFormatProperty); }
            set { SetValue(TimeFormatProperty, value); }
        }
        
        #endregion
        
        #region Private Fields
        
        private DispatcherTimer _timer;
        private DateTime _startTime;
        private TimeSpan _previousElapsed;
        
        #endregion
        
        #region Events
        
        /// <summary>
        /// Event raised when the timer starts
        /// </summary>
        public event EventHandler TimerStarted;
        
        /// <summary>
        /// Event raised when the timer pauses
        /// </summary>
        public event EventHandler TimerPaused;
        
        /// <summary>
        /// Event raised when the timer stops
        /// </summary>
        public event EventHandler TimerStopped;
        
        /// <summary>
        /// Event raised when the timer resets
        /// </summary>
        public event EventHandler TimerReset;
        
        #endregion
        
        /// <summary>
        /// Initializes a new instance of the TimerWidgetControl class
        /// </summary>
        public TimerWidgetControl()
        {
            InitializeComponent();
            
            // Initialize the timer
            _timer = new DispatcherTimer();
            _timer.Tick += Timer_Tick;
            _timer.Interval = TimeSpan.FromSeconds(1);
            
            Loaded += TimerWidgetControl_Loaded;
            UpdateButtonStates();
            UpdateTimerDisplay();
        }
        
        private void TimerWidgetControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (AutoStart)
            {
                StartTimer();
            }
        }
        
        #region Timer Methods
        
        /// <summary>
        /// Starts the timer
        /// </summary>
        public void StartTimer()
        {
            if (!IsRunning)
            {
                _startTime = DateTime.Now;
                _timer.Start();
                IsRunning = true;
                TimerStarted?.Invoke(this, EventArgs.Empty);
            }
        }
        
        /// <summary>
        /// Pauses the timer
        /// </summary>
        public void PauseTimer()
        {
            if (IsRunning)
            {
                _timer.Stop();
                _previousElapsed = TimeElapsed;
                IsRunning = false;
                TimerPaused?.Invoke(this, EventArgs.Empty);
            }
        }
        
        /// <summary>
        /// Stops the timer
        /// </summary>
        public void StopTimer()
        {
            if (_timer.IsEnabled)
            {
                _timer.Stop();
            }
            
            IsRunning = false;
            TimerStopped?.Invoke(this, EventArgs.Empty);
        }
        
        /// <summary>
        /// Resets the timer
        /// </summary>
        public void ResetTimer()
        {
            StopTimer();
            _previousElapsed = TimeSpan.Zero;
            TimeElapsed = TimeSpan.Zero;
            TimerReset?.Invoke(this, EventArgs.Empty);
        }
        
        private void Timer_Tick(object? sender, EventArgs e)
        {
            TimeElapsed = _previousElapsed.Add(DateTime.Now - _startTime);
        }
        
        #endregion
        
        #region Button Event Handlers
        
        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            StartTimer();
        }
        
        private void PauseButton_Click(object sender, RoutedEventArgs e)
        {
            PauseTimer();
        }
        
        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopTimer();
        }
        
        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            ResetTimer();
        }
        
        #endregion
        
        #region Property Change Handlers
        
        private static void OnTimeElapsedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is TimerWidgetControl control)
            {
                control.UpdateTimerDisplay();
            }
        }
        
        private static void OnIsRunningChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is TimerWidgetControl control)
            {
                control.UpdateButtonStates();
            }
        }
        
        private static void OnTimeFormatChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is TimerWidgetControl control)
            {
                control.UpdateTimerDisplay();
            }
        }
        
        private void UpdateButtonStates()
        {
            StartButton.IsEnabled = !IsRunning;
            PauseButton.IsEnabled = IsRunning;
            StopButton.IsEnabled = IsRunning || TimeElapsed > TimeSpan.Zero;
            ResetButton.IsEnabled = TimeElapsed > TimeSpan.Zero;
        }
        
        private void UpdateTimerDisplay()
        {
            TimerDisplay.Text = TimeElapsed.ToString(TimeFormat);
        }
        
        #endregion
    }
}
